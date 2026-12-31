using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal static class CaptionServices
{
    private static readonly HttpClient Local = MakeClient(false), Remote = MakeClient(true);
    private static HttpClient MakeClient(bool useProxy) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = useProxy,
        ConnectTimeout = TimeSpan.FromSeconds(12), PooledConnectionLifetime = TimeSpan.FromMinutes(3)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    internal static Uri Endpoint(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Length > 2048 || endpoint.Any(char.IsControl) ||
            endpoint.Contains('\\') || !Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps && !(url.Scheme == Uri.UriSchemeHttp && IsLocal(url)) ||
            url.Port == 0 || url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0)
            throw new InvalidDataException("Use an HTTPS translation URL or a local HTTP server. Enter the API key separately.");
        return url;
    }

    private static bool IsLocal(Uri url) => url.IdnHost.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        IPAddress.TryParse(url.IdnHost, out var ip) && IPAddress.IsLoopback(ip);

    internal static Task<string[]> TranslateAsync(string[] text, string endpoint, string? apiKey, CancellationToken token)
    {
        var url = Endpoint(endpoint);
        return TranslateBatches(text, url, apiKey, token, IsLocal(url) ? Local : Remote);
    }

    internal static async Task<string[]> TranslateBatches(string[] text, Uri url, string? apiKey, CancellationToken token,
        HttpClient client)
    {
        token.ThrowIfCancellationRequested();
        var result = (string[])text.Clone();
        // Keep original cue indices and line breaks. Never send timing metadata, file paths or media.
        var pending = Enumerable.Range(0, text.Length).Where(i => !string.IsNullOrWhiteSpace(text[i])).ToArray();
        var batch = new List<string>(24);
        for (int start = 0; start < pending.Length; start += batch.Count)
        {
            token.ThrowIfCancellationRequested();
            batch.Clear();
            int size = 0;
            for (int i = start; i < pending.Length && batch.Count < 24; i++)
            {
                string cue = text[pending[i]];
                if (cue.Length > 4000) throw new InvalidDataException("Split subtitle cues longer than 4,000 characters before translating.");
                if (size + cue.Length > 4000) break;
                size += cue.Length;
                batch.Add(cue);
            }
            var payload = new Dictionary<string, object>
            {
                ["q"] = batch, ["source"] = "auto", ["target"] = "bn", ["format"] = "text"
            };
            if (!string.IsNullOrWhiteSpace(apiKey)) payload["api_key"] = apiKey;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload) };
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new InvalidDataException($"Translation service returned HTTP {(int)response.StatusCode}. Check the endpoint, API key and Bengali support.");
                await response.Content.LoadIntoBufferAsync(1024 * 1024, timeout.Token).ConfigureAwait(false);
                var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
                using var json = JsonDocument.Parse(bytes);
                var translated = json.RootElement.GetProperty("translatedText");
                if (translated.ValueKind == JsonValueKind.Array && translated.GetArrayLength() != batch.Count ||
                    translated.ValueKind != JsonValueKind.Array && batch.Count != 1)
                    throw new InvalidDataException("The translation service returned a different number of cues.");
                for (int i = 0; i < batch.Count; i++)
                {
                    string? cue = (translated.ValueKind == JsonValueKind.Array ? translated[i] : translated).GetString();
                    if (string.IsNullOrWhiteSpace(cue) || cue.Length > 16000 || cue.Contains('\0'))
                        throw new InvalidDataException("The service returned an invalid translation.");
                    result[pending[start + i]] = cue;
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            { throw new InvalidDataException("Translation timed out. Check the service and retry."); }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or
                JsonException or KeyNotFoundException or NotSupportedException)
            { throw new InvalidDataException("Could not translate. Check the LibreTranslate address and support for Bengali."); }
        }
        return result;
    }

    internal static async Task<string> TranscribeAsync(string mediaPath, PlayerData prefs, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string? work = null;
        try
        {
            if (!PlayerData.Local(mediaPath) || !File.Exists(mediaPath))
                throw new InvalidDataException("Open a local audio or video file before transcribing.");
            string ffmpeg = RequireFile(prefs.Ffmpeg, "Choose your local ffmpeg.exe.", "ffmpeg.exe");
            string whisper = RequireFile(prefs.Whisper, "Choose whisper-cli.exe from whisper.cpp.", "whisper-cli.exe", "main.exe");
            string model = RequireFile(prefs.Model, "Choose a local whisper.cpp model file.");
            work = Directory.CreateTempSubdirectory("CCPlayer-Captions-").FullName;
            await RunAsync(ffmpeg, work, token, "FFmpeg could not extract audio. Check the audio stream and free space.",
                "-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-protocol_whitelist", "file",
                "-i", mediaPath, "-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1",
                "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le", "speech.wav").ConfigureAwait(false);
            await RunAsync(whisper, work, token, "Whisper could not transcribe this file. Check the program and model.",
                "-m", model, "-f", "speech.wav", "-l", "auto", "-osrt", "-of", "captions").ConfigureAwait(false);
            var output = new FileInfo(Path.Combine(work, "captions.srt"));
            if (!output.Exists || output.Length is 0 or > 16 * 1024 * 1024)
                throw new InvalidDataException("Whisper returned no subtitles or the result was too large.");
            string srt = await File.ReadAllTextAsync(output.FullName, Encoding.UTF8, token).ConfigureAwait(false);
            if (!srt.Contains("-->")) throw new InvalidDataException("Whisper returned no timed subtitles.");
            return srt;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException
            or NotSupportedException or ArgumentException)
        { throw new InvalidDataException("Could not run the local transcription tools. Check the selected files, permissions and free space."); }
        finally
        {
            if (work != null)
            {
                // Delete only our known output files. Never follow subdirectories created by another process.
                foreach (string name in new[] { "speech.wav", "captions.srt" })
                {
                    try { File.Delete(Path.Combine(work, name)); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                try { Directory.Delete(work); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    internal static string RequireFile(string path, string message, params string[] names)
    {
        if (string.IsNullOrWhiteSpace(path) || !MediaFiles.IsLocalPath(path) || !File.Exists(path) ||
            names.Length > 0 && !names.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException(message);
        return Path.GetFullPath(path);
    }

    internal static async Task RunAsync(string executable, string work, CancellationToken token, string error, params string[] args)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidDataException(error);
        try
        {
            await process.WaitForExitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }
            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await process.WaitForExitAsync(grace.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            throw;
        }
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new InvalidDataException(error);
    }
}
