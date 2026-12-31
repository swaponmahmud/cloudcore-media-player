using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private sealed class StudioResponse(bool recognition = false) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            if (recognition)
            {
                var form = (MultipartFormDataContent)request.Content!;
                Check(request.RequestUri?.AbsoluteUri == "https://api.audd.io/" && form.Count() == 2 &&
                    await form.First().ReadAsStringAsync(token) == "test-token" &&
                    form.Last().Headers.ContentDisposition?.FileName?.Trim('"') == "clip.mp3" &&
                    (await form.Last().ReadAsByteArrayAsync(token)).Length is > 1000 and < 1024 * 1024,
                    "AudD receives a bounded anonymous audio excerpt");
                return new(HttpStatusCode.OK) { Content = new StringContent(
                    """{"status":"success","result":{"artist":"Studio","title":"Test signal"}}""") };
            }
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var root = body.RootElement;
            if (request.RequestUri?.AbsoluteUri != "http://127.0.0.1:11434/api/generate" ||
                root.GetProperty("model").GetString() != "test:local" || root.GetProperty("stream").GetBoolean() ||
                root.GetProperty("prompt").GetString()!.Length is < 1 or > 4800)
                throw new InvalidOperationException("Unexpected Ollama request");
            return new(HttpStatusCode.OK) { Content = new StringContent("""{"response":"Local summary"}""") };
        }
    }

    private static void TestStudio(string dir)
    {
        Check(StudioJob.ParseTime("1:01:02.005") == 3662.005m && StudioJob.ParseTime("0.25") == 0.25m,
            "Studio frame selection uses invariant timestamps");
        foreach (string bad in new[] { "00:61:00", "1:60", "-2", "NaN", "2 -y", "" })
        {
            try { StudioJob.ParseTime(bad); throw new InvalidOperationException("Accepted malformed trim time"); }
            catch (InvalidDataException) { }
        }

        Cue[] captions = [new(100, 4000, "আজকে আকাশ অনেক সুন্দর"),
            new(4100, 7000, "A quick offline alignment test.")];
        var shifted = captions.Select(c => c with { Start = c.Start + 1350, End = c.End + 1350 }).ToArray();
        var aligned = StudioAnalysis.Align(captions, shifted, CancellationToken.None);
        Check(aligned.Offset == 1350 && aligned.Cues.SequenceEqual(shifted) && captions[0].Start == 100,
            "Bengali and English subtitle alignment preserves original text and input timing");
        try
        {
            StudioAnalysis.Align(captions, [new(0, 100, "unrelated")], CancellationToken.None);
            throw new InvalidOperationException("Accepted unrelated subtitles");
        }
        catch (InvalidDataException) { }
        var export = new StudioJob(StudioMode.Video, Path.Combine(dir, "input & name.mkv"), "mp4",
            0.25m, 1.75m, StudioEffect.Voice);
        var args = export.Arguments("sample.mp4");
        Check(args.Contains("file") && args.Contains(export.Source) && args.Contains("1.5") && args.Contains("-n")
            && args.Contains("-map_metadata") && args.Contains("0:V:0") && export.AudioFilter().Contains("arnndn="),
            "Studio uses discrete arguments, neural audio filter, trimmed range and local inputs");

        Task.Run(async () =>
        {
            var handler = new StudioResponse();
            using var client = new HttpClient(handler);
            Cue[] transcript = [new(0, 100, new string('a', 9900))];
            string result = await StudioAnalysis.SummarizeAsync(transcript, "test:local", CancellationToken.None, client);
            Check(handler.Requests == 4 && result == "Local summary", "Local analysis splits and synthesizes long transcripts");
            try
            {
                await StudioAnalysis.SummarizeAsync(transcript, "test:cloud", CancellationToken.None, client);
                throw new InvalidOperationException("Accepted cloud model");
            }
            catch (InvalidDataException) { }
            string? ffmpeg = Environment.GetEnvironmentVariable("CC_PLAYER_FFMPEG");
            if (!string.IsNullOrWhiteSpace(ffmpeg))
                await TestStudioFFmpeg(Directory.CreateDirectory(Path.Combine(dir, "Studio tests")).FullName, ffmpeg);
            else Console.WriteLine("SKIP Studio integration (set CC_PLAYER_FFMPEG to a trusted local FFmpeg build)");
        }).GetAwaiter().GetResult();
    }

    private static async Task TestStudioFFmpeg(string folder, string exe)
    {
        var token = CancellationToken.None;
        if (!Path.GetFileName(exe).Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
        {
            string renamed = Path.Combine(folder, "ffmpeg.exe");
            File.Copy(exe, renamed);
            exe = renamed;
        }
        string source = Path.Combine(folder, "test signal & color.mp4");
        await CaptionServices.RunAsync(exe, folder, token, "Cannot create Studio fixture.",
            "-nostdin", "-loglevel", "error", "-n", "-f", "lavfi", "-i", "testsrc2=s=96x64:r=24:d=4",
            "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=4", "-ac", "2", "-c:a", "aac",
            "-c:v", "libx264", "-pix_fmt", "yuv420p", source);

        async Task<string> Render(StudioMode mode, string format, StudioEffect effect = StudioEffect.None)
        {
            var job = new StudioJob(mode, source, format, 0.25m, 1.25m, effect,
                Environment.GetEnvironmentVariable("CC_PLAYER_ARNNDN") ?? "",
                Environment.GetEnvironmentVariable("CC_PLAYER_ESRGAN") ?? "");
            if (mode == StudioMode.Recover) job = job with { Start = 0, End = null };
            if (mode == StudioMode.Upscale) job = job with { End = 3.25m }; // cross a batch boundary
            string output = Path.Combine(folder, $"{mode}-{effect}.{format}");
            string path = await StudioRender.ExportAsync(job, output, exe, token);
            Check(path == output && new FileInfo(path).Length > 128, $"FFmpeg {mode} {effect} to {format}");
            return path;
        }
        foreach (string format in StudioJob.Formats(StudioMode.Video)) await Render(StudioMode.Video, format);
        foreach (string format in StudioJob.Formats(StudioMode.Audio)) await Render(StudioMode.Audio, format);
        foreach (string format in StudioJob.Formats(StudioMode.Recover)) await Render(StudioMode.Recover, format);
        await Render(StudioMode.Extract, "mp3");
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CC_PLAYER_ESRGAN")))
            await Render(StudioMode.Upscale, "mp4");
        else Console.WriteLine("SKIP Real-ESRGAN (set CC_PLAYER_ESRGAN to a trusted local Real-ESRGAN NCNN Vulkan executable)");
        List<StudioEffect> effects = [StudioEffect.Karaoke, StudioEffect.Normalize, StudioEffect.Surround, StudioEffect.Virtualizer];
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CC_PLAYER_ARNNDN")))
            effects.AddRange([StudioEffect.NoiseReduction, StudioEffect.Voice]);
        else Console.WriteLine("SKIP neural audio (set CC_PLAYER_ARNNDN to an RNNoise model for FFmpeg)");
        foreach (var effect in effects)
        {
            string wav = await Render(StudioMode.Audio, "wav", effect);
            var data = await File.ReadAllBytesAsync(wav, token);
            int channels = effect == StudioEffect.Surround ? 6 : 2;
            Check(BitConverter.ToInt16(data, 22) == channels && Math.Abs(data.Length - 48000 * 2 * channels) < 4096,
                "Processed one-second preview has the expected channel layout and duration");
        }
        using var test = new HttpClient(new StudioResponse(true));
        Check(await StudioAnalysis.IdentifyAsync(source, 0.5m, exe, "test-token", token, test) == "Test signal\nStudio",
            "Song recognition using FFmpeg and an offline mock response");

        byte[] before = await File.ReadAllBytesAsync(source, token);
        try
        {
            await StudioRender.ExportAsync(new(StudioMode.Video, source, "mp4"), source, exe, token);
            throw new InvalidOperationException("Studio accepted input as output");
        }
        catch (InvalidDataException) { }
        var after = await File.ReadAllBytesAsync(source, token);
        Check(before.SequenceEqual(after), "Studio leaves the original untouched");
        string empty = Path.Combine(folder, "no-video.mp4");
        try
        {
            await StudioRender.ExportAsync(new(StudioMode.Video, source, "mp4", 60), empty, exe, token);
            throw new InvalidOperationException("Studio accepted an empty export");
        }
        catch (InvalidDataException) { }
        Check(!File.Exists(empty) && !Directory.EnumerateFiles(folder, "cc-*").Any(), "Studio cleans up failed exports");
    }
}
