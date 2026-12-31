using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private sealed class ComponentHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(reply(request));
        }
    }

    private static void TestComponents(string dir) => Task.Run(async () =>
    {
        var baseline = ComponentCatalog.Defaults;
        Check(baseline.Length == 5 && baseline.All(spec => spec.Url.StartsWith("https://") &&
            ComponentCatalog.ValidDigest(spec.Sha256) && spec.Size > 0), "Every managed component has HTTPS, size and SHA-256 pins");

        Uri git = new("https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.2/whisper-bin-x64.zip");
        Check(ComponentSource.AllowRedirect(git, new("https://release-assets.githubusercontent.com/media")) &&
            ComponentSource.AllowRedirect(new("https://huggingface.co/model"), new("https://us.aws.cdn.hf.co/data")) &&
            !ComponentSource.AllowRedirect(git, new("https://release-assets.githubusercontent.com.example.net/media")) &&
            !ComponentSource.AllowRedirect(git, new("http://release-assets.githubusercontent.com/media")) &&
            !ComponentSource.AllowRedirect(git, new("https://bad@release-assets.githubusercontent.com/media")) &&
            !ComponentSource.AllowRedirect(git, new("https://release-assets.githubusercontent.com:8080/media")) &&
            !ComponentSource.AllowRedirect(git, new("https://cas-bridge.xethub.hf.co/model")),
            "Redirect policy separates GitHub assets from model hosts and rejects unsafe destinations");

        static HttpResponseMessage Bytes(byte[] data) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
        static HttpResponseMessage Json(object value) => Bytes(JsonSerializer.SerializeToUtf8Bytes(value));
        static string Digest(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        static async Task ExpectFailure(Func<Task> operation)
        {
            try { await operation(); throw new InvalidOperationException("Accepted unsafe component."); }
            catch (InvalidDataException) { }
        }
        var next = baseline[0].WithPin("8.0.2", 1234, new string('a', 64));
        bool mismatch = false;
        using (var api = new HttpClient(new ComponentHandler(req =>
        {
            if (req.RequestUri!.AbsoluteUri == ComponentCatalog.Feed)
                return Json(new { schema = 1, tools = new[] { next, baseline[1] }.Select(spec =>
                    new { id = spec.Id, version = spec.Version, size = spec.Size, sha256 = spec.Sha256 }) });
            if (req.RequestUri.AbsoluteUri != $"https://api.github.com/repos/{next.Repository}/releases/tags/{next.Tag}")
                throw new InvalidOperationException("Unexpected update host.");
            return Json(new { draft = false, prerelease = false, tag_name = next.Tag, assets = new[] {
                new { browser_download_url = next.Url, state = "uploaded", size = next.Size,
                    digest = "sha256:" + (mismatch ? new string('0', 64) : next.Sha256) } } });
        })))
        {
            var feed = new ComponentSource(api);
            Check((await feed.LatestAsync(default))[0] == next, "Component update checked against the upstream stable release");
            mismatch = true;
            await ExpectFailure(() => feed.LatestAsync(default));
            Check(true, "Reject catalog and upstream hash disagreement");
        }

        string profile = Path.Combine(dir, "Component checks");
        byte[] contents = Encoding.UTF8.GetBytes("offline test model file");
        using var fake = new HttpClient(new ComponentHandler(_ => Bytes(contents)));
        var store = new ComponentStore(profile, new ComponentSource(fake));
        var model = baseline.Single(s => s.Id == "noise") with { Size = contents.Length, Sha256 = Digest(contents) };
        Check(!store.AutoUpdates, "Component updates require opt-in");
        store.AutoUpdates = true;
        Check(store.AutoUpdates, "Component update opt-in is persistent");
        store.AutoUpdates = false;
        await store.InstallAsync(model, null, default);
        Check(store.Read(model)?.Version == model.Version && File.Exists(store.Entry(model)), "Managed component install and receipt");

        var newer = model with { Version = "1.1" };
        contents = Encoding.UTF8.GetBytes("different data and size");
        await ExpectFailure(() => store.InstallAsync(newer, null, default));
        Check(Digest(File.ReadAllBytes(store.Entry(model))) == model.Sha256, "Failed component update keeps the previous model");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try
            {
                await store.InstallAsync(newer, null, cancelled.Token);
                throw new InvalidOperationException("Accepted cancelled install");
            }
            catch (OperationCanceledException) { }
        }

        newer = newer with { Size = contents.Length, Sha256 = Digest(contents) };
        await store.InstallAsync(newer, null, default);
        Check(store.Read(model)?.Version == newer.Version && Digest(File.ReadAllBytes(store.Entry(model))) == newer.Sha256,
            "Verified component upgrade replaces an old version");
        string other = Path.Combine(Path.GetDirectoryName(store.Entry(model))!, "user-note.txt");
        File.WriteAllText(other, "keep");
        await ExpectFailure(() => store.InstallAsync(newer with { Version = "1.2" }, null, default));
        await store.RemoveAsync(newer, default);
        Check(File.ReadAllText(other) == "keep" && !File.Exists(store.Entry(model)),
            "Remove deletes managed files only and preserves unrelated files");

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        using (var output = zip.CreateEntry("../escape.txt").Open()) output.WriteByte(1);
        contents = buffer.ToArray();
        var hostile = baseline[0] with { Size = contents.Length, Sha256 = Digest(contents) };
        await ExpectFailure(() => store.InstallAsync(hostile, null, default));
        Check(!File.Exists(Path.Combine(profile, "Components", "escape.txt")) &&
            !Directory.EnumerateDirectories(Path.Combine(profile, "Components"), "pending-*").Any(),
            "Unsafe archive paths fail closed and temporary downloads are removed");

        using var zipBuffer = new MemoryStream();
        using (var zip = new ZipArchive(zipBuffer, ZipArchiveMode.Create, true))
        {
            foreach (string file in new[] { "ffmpeg.exe", "ffprobe.exe", "unexpected.exe" })
            {
                using var output = zip.CreateEntry("release/bin/" + file).Open();
                using var appHost = File.OpenRead(Environment.ProcessPath!);
                appHost.CopyTo(output);
            }
        }
        contents = zipBuffer.ToArray();
        var archive = baseline[0] with { Size = contents.Length, Sha256 = Digest(contents) };
        await store.InstallAsync(archive, null, default);
        string installed = Path.GetDirectoryName(store.Entry(archive))!;
        Check(store.Read(archive)?.Files.Count == 2 && !File.Exists(Path.Combine(installed, "unexpected.exe")),
            "ZIP extraction installs only allowlisted x64 files");
        File.AppendAllText(store.Entry(archive), "modified");
        await ExpectFailure(() => store.RemoveAsync(archive, default));
        Check(File.Exists(store.Entry(archive)), "Uninstall refuses modified executables");
    }).GetAwaiter().GetResult();

    // Explicit integration mode only. Normal smoke checks never contact a download provider.
    private static void VerifyComponents(string dir) => Task.Run(async () =>
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var token = limit.Token;
        var store = new ComponentStore(Path.Combine(dir, "Download verification"), ComponentSource.Shared);
        var specs = ComponentCatalog.Defaults;
        string Entry(string id) => store.Entry(specs.Single(s => s.Id == id));
        foreach (var spec in specs)
        {
            Console.WriteLine($"Download {spec.Name} {spec.Version} ({spec.Size} bytes)");
            await store.InstallAsync(spec, null, token);
            Check(store.Read(spec)?.Sha256 == spec.Sha256 && File.Exists(store.Entry(spec)),
                $"Verified {spec.Name} and installed all required files");
        }
        string ffmpeg = Entry("ffmpeg");
        string? savedFfmpeg = Environment.GetEnvironmentVariable("CC_PLAYER_FFMPEG");
        try
        {
            var clips = Directory.CreateDirectory(Path.Combine(dir, "Managed clip validation")).FullName;
            MediaSamples.Create(clips);
            Environment.SetEnvironmentVariable("CC_PLAYER_FFMPEG",ffmpeg);
            TestClips(clips);
        }
        finally { Environment.SetEnvironmentVariable("CC_PLAYER_FFMPEG",savedFfmpeg); }
        string speech = Path.Combine(dir, "example.wav");
        await CaptionServices.RunAsync(ffmpeg, dir, token, "Managed FFmpeg could not produce a test signal.",
            "-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-f", "lavfi", "-i",
            "anullsrc=channel_layout=mono:sample_rate=16000", "-t", "2", "-c:a", "pcm_s16le", speech);
        await CaptionServices.RunAsync(Entry("whisper"), dir, token, "The managed Whisper CLI could not load its multilingual model.",
            "-m", Entry("tiny"), "-f", speech, "-l", "auto", "-osrt", "-of", "example");
        Check(File.Exists(Path.Combine(dir, "example.srt")), "Managed Whisper CLI runs with the pinned model");
        string processed = Path.Combine(dir, "clean.wav");
        await StudioRender.ExportAsync(new(StudioMode.Audio, speech, "wav", Effect: StudioEffect.NoiseReduction,
            Model: Entry("noise")), processed, ffmpeg, token);
        Check(new FileInfo(processed).Length > 1000, "Managed FFmpeg runs with the pinned RNNoise model");
        foreach (var spec in specs) await store.RemoveAsync(spec, token);
        Check(specs.All(spec => !File.Exists(store.Entry(spec))), "Managed components uninstalled from the isolated profile");
    }).GetAwaiter().GetResult();
}
