using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    // Each attempt needs a fresh GitHub redirect, including attempts to resume a partial file.
    private sealed class RetryHandler(PlayerUpdate release, Func<int, HttpRequestMessage, HttpResponseMessage> reply)
        : HttpMessageHandler
    {
        public int Attempts { get; private set; }
        private Uri? _asset;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.Method != HttpMethod.Get) throw new InvalidOperationException("Expected a GET.");
            if (request.RequestUri!.AbsoluteUri == release.Download)
            {
                if (++Attempts > 3) throw new InvalidOperationException("Too many update attempts.");
                _asset = new Uri($"https://release-assets.githubusercontent.com/fixture/{Attempts}");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
                    { RequestMessage = request, Headers = { Location = _asset } });
            }
            if (request.RequestUri != _asset) throw new InvalidOperationException("Expected a fresh CDN URL.");
            _asset = null;
            var response = reply(Attempts, request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    // Deliver an exact prefix and then wait for either the read deadline or an explicit cancel.
    private sealed class StalledBody(byte[] bytes, int prefix, Action? onStall) : MemoryStream(bytes, writable: false)
    {
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            ReadAsync(buffer.AsMemory(offset, count), token).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (Position < prefix) return Read(buffer.Span[..Math.Min(buffer.Length, prefix - (int)Position)]);
            onStall?.Invoke();
            using var guard = CancellationTokenSource.CreateLinkedTokenSource(token);
            guard.CancelAfter(TimeSpan.FromSeconds(5));
            try { await Task.Delay(Timeout.InfiniteTimeSpan, guard.Token); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new InvalidOperationException("Stalled read did not receive the download deadline.");
            }
            return 0;
        }
    }

    private static async Task TestUpdateRetries(string dir)
    {
        const int prefix = 17483;
        var bytes = new byte[128 * 1024];
        new Random(732).NextBytes(bytes);
        var release = new PlayerUpdate(new Version(2, 0, 1), true, "cloud-core-media-player-v2.0.1-preview.1",
            bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        string file = Path.Combine(dir, "retry-setup.bin");
        bool NoFiles() => !File.Exists(file) && !File.Exists(file + ".partial");
        HttpResponseMessage Full() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        HttpResponseMessage Stall(Action? onStall = null) =>
            new(HttpStatusCode.OK) { Content = new StreamContent(new StalledBody(bytes, prefix, onStall)) };
        async Task Fetch(RetryHandler handler, CancellationToken token = default)
        {
            using var http = new HttpClient(handler);
            var client = new GitHubUpdates(http, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(200));
            await client.DownloadAsync(release, file, null, token);
        }
        void Verify(RetryHandler handler, string name)
        {
            Check(handler.Attempts == 2 && File.ReadAllBytes(file).SequenceEqual(bytes) &&
                !File.Exists(file + ".partial"), name);
            File.Delete(file);
        }

        var transient = new RetryHandler(release, (attempt, _) =>
            attempt == 1 ? throw new TaskCanceledException("Simulated connection timeout.") : Full());
        await Fetch(transient);
        Verify(transient, "retry a timed-out GitHub CDN request with a fresh redirect");

        foreach (string behavior in new[] { "resume", "restart", "bad range" })
        {
            var handler = new RetryHandler(release, (attempt, request) =>
            {
                if (attempt == 1) return Stall();
                if (request.Headers.Range?.ToString() != $"bytes={prefix}-")
                    throw new InvalidOperationException("Wrong byte range sent to the CDN.");
                if (behavior == "restart") return Full();
                // Even correct bytes and digest must not mask an inconsistent Content-Range.
                int shift = behavior == "bad range" ? 1 : 0;
                var part = new ByteArrayContent(bytes, prefix, bytes.Length - prefix);
                part.Headers.ContentRange = new ContentRangeHeaderValue(prefix - shift, bytes.Length - 1 - shift, bytes.Length);
                return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = part };
            });
            if (behavior != "bad range")
            {
                await Fetch(handler);
                Verify(handler, behavior == "resume" ? "resume a stalled body from the first missing byte" :
                    "restart file and digest when the server ignores Range");
                continue;
            }
            try { await Fetch(handler); throw new InvalidOperationException("Accepted a bad Content-Range."); }
            catch (InvalidDataException)
            {
                Check(handler.Attempts == 2 && NoFiles(), "reject wrong Content-Range without retaining or retrying it");
            }
        }

        using var cancel = new CancellationTokenSource();
        var cancelled = new RetryHandler(release, (_, _) => Stall(cancel.Cancel));
        try { await Fetch(cancelled, cancel.Token); throw new InvalidOperationException("Ignored cancellation."); }
        catch (OperationCanceledException)
        {
            Check(cancel.IsCancellationRequested && cancelled.Attempts == 1 && NoFiles(), "cancel a stalled read without retry");
        }

        var exhausted = new RetryHandler(release, (attempt, _) =>
            attempt == 1 ? Stall() : throw new TaskCanceledException("Simulated repeated timeout."));
        try { await Fetch(exhausted); throw new InvalidOperationException("Unexpected download success."); }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            Check(exhausted.Attempts == 3 && NoFiles(), "stop after three attempts and remove the partial installer");
        }
    }
}
