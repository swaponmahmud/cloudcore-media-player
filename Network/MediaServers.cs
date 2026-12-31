using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal sealed record MediaServers(string Movies = "https://amaderftp.com/trending.php?feed=1",
    string Television = "https://tv.amaderftp.com/api/iptv/public", bool Detect = true)
{
    internal const string FileName = "media-servers.json";
    private static readonly HttpClient PresenceClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, Credentials = null,
        ConnectTimeout = TimeSpan.FromSeconds(3)
    }) { Timeout = TimeSpan.FromSeconds(5) };

    internal static Uri Endpoint(string candidate)
    {
        var url = TvFeed.WebAddress(candidate.Trim());
        if (url.Port == 0 || url.Fragment != "" || url.IsLoopback || url.HostNameType == UriHostNameType.Unknown ||
            IPAddress.TryParse(url.DnsSafeHost, out var ip) && (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) ||
                ip.IsIPv6Multicast || ip.IsIPv6LinkLocal || ip.GetAddressBytes() is [169, 254, _, _] or [>= 224, _, _, _]))
            throw new InvalidDataException("Enter an HTTP(S) media server address without credentials or fragments.");
        return (url.Host, url.PathAndQuery) switch
        {
            ("amaderftp.com", "/") => new Uri(url, "trending.php?feed=1"),
            ("tv.amaderftp.com", "/") => new Uri(url, "api/iptv/public"),
            _ => url
        };
    }

    private static bool CanSave(Uri url) => url.Query.Length == 0 ||
        (url.AbsolutePath.EndsWith("/trending.php", StringComparison.OrdinalIgnoreCase) && url.Query == "?feed=1");

    internal static MediaServers Load(string root)
    {
        try
        {
            var file = new FileInfo(Path.Combine(root, FileName));
            if (file is { Exists: true, Length: > 0 and <= 65000 } &&
                JsonSerializer.Deserialize<MediaServers>(File.ReadAllText(file.FullName)) is { Movies: not null, Television: not null } saved &&
                CanSave(Endpoint(saved.Movies)) && CanSave(Endpoint(saved.Television))) return saved;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or ArgumentException or UriFormatException) { }
        return new MediaServers();
    }

    internal bool Persist(string root)
    {
        if (!CanSave(Endpoint(Movies)) || !CanSave(Endpoint(Television))) return false;
        Directory.CreateDirectory(root);
        var temporary = Path.Combine(root, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, Path.Combine(root, FileName), true);
        }
        finally { File.Delete(temporary); }
        return true;
    }

    internal static bool LocalRoute(IPAddress ip) => LanAddress.Private(ip) ||
        ip.GetAddressBytes() is [100, >= 64 and <= 127, _, _] ||
        ip.AddressFamily == AddressFamily.InterNetworkV6 && ip.IsIPv6UniqueLocal;

    // DNS for the two configured servers only. Never sweep addresses or try guessed ports.
    // A public DNS result alone does not establish that the subscriber is on the ISP network.
    internal static async Task<string> Presence(string address, CancellationToken token)
    {
        try
        {
            var endpoint = Endpoint(address);
            IPAddress[] ips = await Dns.GetHostAddressesAsync(endpoint.DnsSafeHost, token).ConfigureAwait(false);
            if (ips.Length == 0) return "No DNS result";
            bool local = ips.All(LocalRoute);
            if (!local && endpoint.Host is not ("amaderftp.com" or "tv.amaderftp.com")) return "Public DNS";
            if (!CanSave(endpoint)) return "Manual connection";
            using var request = new HttpRequestMessage(HttpMethod.Head, endpoint);
            using var response = await PresenceClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Forbidden) return "ISP access required";
            if (!response.IsSuccessStatusCode) return "Unavailable";
            if (response.Headers.Contains("X-WebTV-Revision")) return "ISP TV available";
            return local ? "Local server online" : "Server online";
        }
        catch (Exception ex) when (ex is SocketException or HttpRequestException or OperationCanceledException or ArgumentException or InvalidDataException)
        { return "Unreachable"; }
    }
}

internal sealed record MovieCard(string Title, string Category, Uri Source, Uri? Poster, string Year = "", bool Folder = false)
{
    internal string GuideId { get; init; } = "";
    public string Label => Title;
    public string Subtitle => Folder ? "Browse  ›" : Year == "" ? Category : $"{Year}  ·  {Category}";
    public string Initial => System.Globalization.StringInfo.GetNextTextElement(Title).ToUpperInvariant();
    internal bool Matches(string search, string? category) =>
        (string.IsNullOrEmpty(category) || Category.Equals(category, StringComparison.OrdinalIgnoreCase)) &&
        (Title.Contains(search, StringComparison.OrdinalIgnoreCase) || Category.Contains(search, StringComparison.OrdinalIgnoreCase) ||
         Year.Contains(search, StringComparison.OrdinalIgnoreCase));
}
