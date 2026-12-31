using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal sealed record ComponentProgress(string Message, long Bytes = 0, long Total = 0);

internal sealed class ComponentSource(HttpClient client)
{
    internal static ComponentSource Shared { get; } = new(new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(20),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }) { Timeout = Timeout.InfiniteTimeSpan });

    private static HttpRequestMessage Get(Uri uri)
    {
        var message = new HttpRequestMessage(HttpMethod.Get, uri);
        message.Headers.UserAgent.ParseAdd("CloudCoreMediaPlayer/" + typeof(ComponentSource).Assembly.GetName().Version!.ToString(3));
        return message;
    }

    private static bool Safe(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;

    internal static bool AllowRedirect(Uri origin, Uri next) => Safe(next) && origin.IdnHost switch
    {
        "github.com" => next.IdnHost is "release-assets.githubusercontent.com" or "objects.githubusercontent.com"
            or "github-releases.githubusercontent.com",
        // Public file hosts from huggingface.co/.well-known/meta.json. Never accept general cloud hosts.
        "huggingface.co" => next.IdnHost is "cas-bridge.xethub.hf.co" or "cas-bridge.xethub-eu.hf.co"
            or "transfer.xethub.hf.co" or "transfer.xethub-eu.hf.co" or "cdn-lfs.huggingface.co" or "cdn-lfs.hf.co"
            or "cdn-lfs-us-1.hf.co" or "cdn-lfs-eu-1.hf.co" or "aws.cdn.hf.co" or "us.aws.cdn.hf.co"
            or "us-east-1.aws.cdn.hf.co" or "us-west-2.aws.cdn.hf.co" or "eu-west-3.aws.cdn.hf.co"
            or "ap-southeast-1.aws.cdn.hf.co" or "us.gcp.cdn.hf.co" or "us-east1.us.gcp.cdn.hf.co"
            or "us-central1.us.gcp.cdn.hf.co" or "us-west4.us.gcp.cdn.hf.co" or "europe-west4.us.gcp.cdn.hf.co"
            or "asia-southeast1.us.gcp.cdn.hf.co",
        _ => false
    };

    private async Task<JsonDocument> RequestJson(string url, CancellationToken token)
    {
        using var request = Get(new Uri(url));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(1024 * 1024, token).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
    }

    internal async Task<ComponentSpec[]> LatestAsync(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        using var json = await RequestJson(ComponentCatalog.Feed, deadline.Token).ConfigureAwait(false);
        var specs = ComponentCatalog.ReadPins(json.RootElement);
        foreach (var spec in specs.Where((entry, i) => entry.Version != ComponentCatalog.Defaults[i].Version))
        {
            using var release = await RequestJson($"https://api.github.com/repos/{spec.Repository}/releases/tags/{spec.Tag}",
                deadline.Token).ConfigureAwait(false);
            ComponentCatalog.VerifyUpstream(spec, release.RootElement);
        }
        return specs;
    }

    private async Task<HttpResponseMessage> DownloadResponse(Uri origin, CancellationToken token)
    {
        if (!Safe(origin) || origin.IdnHost is not ("github.com" or "huggingface.co" or "raw.githubusercontent.com"))
            throw new InvalidDataException("Untrusted component host.");
        Uri url = origin;
        for (int i = 0; i < 4; i++)
        {
            using var request = Get(url);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if (response.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.MovedPermanently or
                    HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
                    throw new HttpRequestException("Unexpected HTTP response.", null, response.StatusCode);
                if (response.Headers.Location is not { } location || !AllowRedirect(origin, location))
                    throw new InvalidDataException("The component download was redirected to an untrusted destination.");
                url = location;
            }
        }
        throw new InvalidDataException("Too many download redirects.");
    }

    private async Task ReceiveAsync(ComponentSpec spec, Stream output, IProgress<ComponentProgress>? progress,
        CancellationToken token)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
        idle.CancelAfter(TimeSpan.FromSeconds(60));
        using var response = await DownloadResponse(new Uri(spec.Url), idle.Token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != spec.Size)
            throw new InvalidDataException("Unexpected component size. Check for a newer catalog.");
        await using var stream = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
        byte[] buffer = new byte[131072];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long received = 0, lastReport = 0;
        while (true)
        {
            idle.CancelAfter(TimeSpan.FromSeconds(60));
            int count = await stream.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
            if (count == 0) break;
            received += count;
            if (received > spec.Size) throw new InvalidDataException("Component exceeded its published size.");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), idle.Token).ConfigureAwait(false);
            if (Environment.TickCount64 - lastReport >= 100 || received == spec.Size)
            {
                progress?.Report(new("Downloading " + spec.Name, received, spec.Size));
                lastReport = Environment.TickCount64;
            }
        }
        if (received != spec.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(spec.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The downloaded component failed SHA-256 verification. Nothing was installed.");
        await output.FlushAsync(token).ConfigureAwait(false);
        output.Position = 0;
    }

    internal async Task DownloadAsync(ComponentSpec spec, Stream output, IProgress<ComponentProgress>? progress,
        CancellationToken token)
    {
        for (int attempt = 1; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            output.SetLength(0);
            output.Position = 0;
            progress?.Report(new(attempt == 1 ? "Connecting for " + spec.Name : "Retrying " + spec.Name));
            try
            {
                await ReceiveAsync(spec, output, progress, token).ConfigureAwait(false);
                return;
            }
            catch (Exception error) when (attempt < 3 && !token.IsCancellationRequested &&
                error is OperationCanceledException or HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout
                    or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable
                    or HttpStatusCode.GatewayTimeout })
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt), token).ConfigureAwait(false);
            }
        }
    }
}
