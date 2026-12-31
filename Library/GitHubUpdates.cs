using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudCoreMediaPlayer;

internal sealed record PlayerUpdate(Version Version, bool IsPreview, string Tag, long Size, string Sha256)
{
    public string Page => $"{GitHubUpdates.Releases}/tag/{Tag}";
    public string Download => $"{GitHubUpdates.Releases}/download/{Tag}/Setup.exe";
}

internal sealed class GitHubUpdates(HttpClient http)
{
    private const string Repo = "swaponmahmud/cloudcore-media-player";
    internal const string Releases = $"https://github.com/{Repo}/releases";
    private const string Feed = $"https://api.github.com/repos/{Repo}/releases?per_page=100";
    private const long SizeLimit = 512L * 1024 * 1024;
    private static readonly Regex ReleaseTag = new(
        @"\A(?:cloud-core-media-player-v|v)?([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})(?:-(?:preview|alpha|beta|rc)\.([0-9]{1,6}))?\z",
        RegexOptions.CultureInvariant);

    internal static GitHubUpdates Shared { get; } = new(new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(12),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }) { Timeout = Timeout.InfiniteTimeSpan });

    private static HttpRequestMessage Get(Uri uri, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("CloudCoreMediaPlayer/" + typeof(GitHubUpdates).Assembly.GetName().Version!.ToString(3));
        request.Headers.Accept.ParseAdd(accept);
        return request;
    }

    internal async Task<PlayerUpdate?> CheckAsync(Version installed, bool includePreviews, CancellationToken token)
    {
        using var request = Get(new Uri(Feed), "application/vnd.github+json");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(8 * 1024 * 1024, token).ConfigureAwait(false);
        var data = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        try
        {
            using var json = JsonDocument.Parse(data);
            if (json.RootElement.ValueKind != JsonValueKind.Array) throw InvalidRelease();
            // WiX uses a three-part MSI version. A different suffix alone cannot upgrade it.
            var current = new Version(installed.Major, installed.Minor, Math.Max(installed.Build, 0));
            PlayerUpdate? best = null;
            JsonElement selected = default;
            int sequence = -1;
            foreach (var release in json.RootElement.EnumerateArray())
            {
                if (release.GetProperty("draft").GetBoolean()) continue;
                string tag = release.GetProperty("tag_name").GetString() ?? "";
                var match = ReleaseTag.Match(tag);
                if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var version) || version <= current) continue;
                bool preview = release.GetProperty("prerelease").GetBoolean() || match.Groups[2].Success;
                if (preview && !includePreviews) continue;
                int number = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 0;
                if (best != null && (version < best.Version || (version == best.Version &&
                    (!best.IsPreview || (preview && number <= sequence))))) continue;
                best = new(version, preview, tag, 0, "");
                selected = release;
                sequence = number;
            }
            if (best == null) return null;
            var assets = selected.GetProperty("assets").EnumerateArray()
                .Where(a => a.GetProperty("name").GetString() == "Setup.exe").ToArray();
            if (assets.Length != 1) throw InvalidRelease();
            var asset = assets[0];
            long size = asset.GetProperty("size").GetInt64();
            string digest = asset.GetProperty("digest").GetString() ?? "";
            if (asset.GetProperty("state").GetString() != "uploaded" ||
                asset.GetProperty("browser_download_url").GetString() != best.Download ||
                size is < 1 or > SizeLimit || !Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
                throw InvalidRelease();
            return best with { Size = size, Sha256 = digest[7..] };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw InvalidRelease(ex);
        }
    }

    private static InvalidDataException InvalidRelease(Exception? inner = null) =>
        new("GitHub did not return a complete, verifiable CC Player release. Try again later.", inner);

    private async Task<HttpResponseMessage> OpenAssetAsync(PlayerUpdate update, CancellationToken token)
    {
        var url = new Uri(update.Download);
        for (int hop = 0; hop <= 4; hop++)
        {
            using var request = Get(url, "application/octet-stream");
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is < 300 or > 399) response.EnsureSuccessStatusCode();
                if (response.Headers.Location is not { IsAbsoluteUri: true } location ||
                    location.Scheme != Uri.UriSchemeHttps || !location.IsDefaultPort || location.UserInfo.Length != 0 ||
                    location.IdnHost is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException("GitHub sent an unexpected download address.");
                url = location;
            }
        }
        throw new InvalidDataException("Too many redirects while downloading the update.");
    }

    internal async Task DownloadAsync(PlayerUpdate update, string destination, IProgress<int>? progress, CancellationToken token)
    {
        using var response = await OpenAssetAsync(update, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != update.Size)
            throw new InvalidDataException("The installer size differs from the GitHub release.");
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        string partial = destination + ".partial";
        var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        try
        {
            await using (output)
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[65536];
                long total = 0;
                int last = -1;
                int read;
                while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > update.Size) throw new InvalidDataException("The installer exceeded its expected size.");
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    int percent = (int)(100 * total / update.Size);
                    if (last != percent) progress?.Report(last = percent);
                }
                if (total != update.Size || !update.Sha256.Equals(Convert.ToHexString(hash.GetHashAndReset()), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The download failed the SHA-256 or size check. Please retry.");
            }
            token.ThrowIfCancellationRequested();
            File.Move(partial, destination);
        }
        catch
        {
            try { File.Delete(partial); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
