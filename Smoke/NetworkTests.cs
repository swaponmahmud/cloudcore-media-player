using System.IO;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestNetwork(string dir)
    {
        TestMediaCenter(dir);
        string user = "test+user", password = "secret?&=code";
        var endpoint = TvNetwork.Endpoint("https://provider.example:8443/sub", user, password);
        Check(endpoint.AbsoluteUri == "https://provider.example:8443/sub/player_api.php?username=test%2Buser&password=secret%3F%26%3Dcode&action=get_live_streams",
            "Xtream Codes encodes credentials and keeps the server path");
        try
        {
            TvNetwork.Endpoint("http://provider.example", user, password);
            throw new InvalidOperationException("Plain HTTP accepted for an Xtream login.");
        }
        catch (InvalidDataException ex) { Check(!ex.Message.Contains("secret"), "Xtream requires HTTPS without echoing credentials"); }
        var rows = TvNetwork.Parse("""[{"name":"Local 1","stream_id":42,"epg_channel_id":"news","category_id":"3"},{"stream_id":"../other"}]"""u8.ToArray(),
            endpoint, user, password);
        var item = new MediaItem(rows[0].Address, rows[0].Name);
        Check(rows.Count == 1 && rows[0].Id == "news" && !item.Source.Contains("secret") &&
            TvNetwork.Resolve(item).Source == "https://provider.example:8443/sub/live/test%2Buser/secret%3F%26%3Dcode/42.ts", "Xtream private channel aliases resolve only for playback");
        string playlist = Path.Combine(dir, "private.m3u");
        try { MediaFiles.Save(playlist, [item]); }
        catch (InvalidDataException) { }
        Check(!File.Exists(playlist) || !File.ReadAllText(playlist).Contains("secret"), "playlist export cannot disclose Xtream credentials");
        TvNetwork.Route(item.Source, "https://backup.example/live");
        Check(TvNetwork.Resolve(item).Source == "https://backup.example/live", "channel failure routes to a backup stream");
        TvNetwork.Route(item.Source, null);
        Check(TvNetwork.Resolve(item).Source.Contains("provider.example"), "return to the primary stream");
        TvNetwork.Clear();
        Check(TvNetwork.Resolve(item) == item, "private stream aliases expire");
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var job = new TvSchedule(rows[0], dir, now, now.AddMinutes(30));
        Check(!job.Due(now.AddTicks(-1)) && job.Due(now) && job.Due(now.AddMinutes(29)) && !job.Due(job.End),
            "scheduled recording window honours start and end boundaries");
        var subnet = new LanAddress(IPAddress.Parse("192.168.10.20"), IPAddress.Parse("255.255.255.0"));
        Check(subnet.Contains(IPAddress.Parse("192.168.10.9")) && !subnet.Contains(IPAddress.Parse("192.168.11.9")) &&
            !subnet.Contains(IPAddress.IPv6Loopback) && !LanAddress.Private(IPAddress.Parse("8.8.8.8")), "network listeners and casting require private subnet peers");
        string? command = null;
        var phone = new PhoneRemote(cmd => command = cmd);
        Check(!phone.Execute("00000000", "toggle") && !phone.Execute(phone.Code, "open C:\\secret") && command == null &&
            phone.Execute(phone.Code, "toggle") && command == "toggle", "phone remote permits only paired playback commands");
        var throttled = new PhoneRemote(_ => throw new InvalidOperationException());
        for (int i = 0; i < 5; ++i) throttled.Execute("00000000", "toggle");
        Check(!throttled.Execute(throttled.Code, "toggle"), "remote blocks guessing after five failed codes");
        static LanRequest? Request(string raw) => LanRequest.Read(new MemoryStream(Encoding.ASCII.GetBytes(raw)), default).GetAwaiter().GetResult();
        Check(Request("POST /control HTTP/1.1\r\nContent-Length: 6\r\n\r\ntoggle") is { Body: "toggle", Path: "/control" } &&
            Request("POST /control HTTP/1.1\r\nContent-Length: 9999999\r\n\r\n") == null &&
            Request("POST /control HTTP/1.1\r\nTransfer-Encoding: chunked\r\n\r\n") == null &&
            Request("GET / HTTP/1.1\r\nHost: first\r\nHost: second\r\n\r\n") == null, "bounded local HTTP framing rejects ambiguous requests");
        Check(MediaShare.Range("bytes=5-29", 10) == (5L, 9L) && MediaShare.Range("bytes=-3", 10) == (7L, 9L) &&
            MediaShare.Range("bytes=5-", 10) == (5L, 9L) && MediaShare.Range("bytes=1-2,4-9", 10) == null &&
            MediaShare.Range("bytes=10-", 10) == null, "DLNA seeking supports byte ranges and rejects invalid ranges");
        string request = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>
            <u:Browse xmlns:u="urn:schemas-upnp-org:service:ContentDirectory:1"><ObjectID>0</ObjectID>
            <BrowseFlag>BrowseDirectChildren</BrowseFlag><StartingIndex>0</StartingIndex></u:Browse>
            </s:Body></s:Envelope>
            """;
        string? result = MediaShare.Soap(request, true, "http://192.168.10.20:8000", "video/mp4", "A & B.mp4", 1400);
        var catalog = XElement.Parse(XElement.Parse(result!).Descendants("Result").Single().Value);
        Check(catalog.Descendants().Any(e => e.Name.LocalName == "title" && e.Value == "A & B.mp4") &&
            catalog.Descendants().Single(e => e.Name.LocalName == "res").Value == "http://192.168.10.20:8000/media" &&
            XElement.Parse(MediaShare.Scpd(true)).Descendants().Any(x => x.Value == "Browse"), "DLNA browse publishes a single escaped item and its media endpoint");
        Check(MediaShare.Soap("<!DOCTYPE test>" + request, true, "", "", "", 0) == null &&
            MediaShare.Soap(request, false, "", "", "", 0) == null, "media server rejects DTDs and mismatched services");
        Check(LibrarySource.Playable("Demo track.flac") && !LibrarySource.Playable("../secret.mp3") &&
            !LibrarySource.Playable(@"C:\outside.mp4") && !LibrarySource.Playable("movie.mp4\n!run") &&
            !LibrarySource.Playable("queue.m3u") && !LibrarySource.Playable("run.exe"), "network library only downloads safe media names");
        try
        {
            _ = new LibrarySource("SFTP", "example.org", "22", "/x\n!run", "user", "");
            throw new InvalidOperationException("Invalid SFTP directory accepted.");
        }
        catch (InvalidDataException) { Check(true, "SFTP rejects control characters before launching OpenSSH"); }
    }

    private static void TestMediaCenter(string dir)
    {
        var servers = new MediaServers();
        var catalog = MediaServers.Endpoint(servers.Movies);
        var live = MediaServers.Endpoint(servers.Television);
        Check(catalog == MediaServers.Endpoint("https://amaderftp.com/") &&
            live == MediaServers.Endpoint("https://tv.amaderftp.com/") &&
            catalog.PathAndQuery == "/trending.php?feed=1" && live.AbsolutePath == "/api/iptv/public",
            "AmaderFTP defaults map to the published movie feed and TV service");
        var posts = ProviderCatalog.Parse("""
          [{"id":"1","title":"Cinema Night","type":"Folder","image":"assets/trending/1.jpg","url":"post.php?post=1"},
           {"id":"2","title":"Demo","type":"File","image":"post.php?post=2&view=cover.png","url":"post.php?post=2"}]
          """u8.ToArray(), catalog, false);
        Check(posts.Count == 2 && posts[0].Folder && posts[0].Poster?.AbsoluteUri == "https://amaderftp.com/assets/trending/1.jpg" &&
            posts[1].Poster?.PathAndQuery == "/post.php?post=2&view=cover.png" && posts[0].Matches("NIGHT", "folder") &&
            !posts[0].Matches("", "File"), "catalog posters, case-insensitive search and category filtering");
        var files = ProviderCatalog.Parse("""
          <article class="file"><a class="download" href="post.php?post=1&amp;download=Folder%2FScreen+Test.mp4">Download</a></article>
          <a href="post.php?post=1&amp;download=app.exe">Download</a><a href="post.php?post=1&amp;view=cover.jpg">Cover</a>
          """u8.ToArray(), posts[0].Source, false);
        Check(files.Count == 1 && files[0].Title == "Screen Test" && !files[0].Folder &&
            files[0].Source.Query.Contains("&download="), "AmaderFTP post resolves video downloads and skips non-video files");
        var channels = ProviderCatalog.Parse("""
          {"channels":[{"id":12,"name":"News","slug":"news","logo":"/images/news.png","url":"/live/news/index.m3u8?public=1"}]}
          """u8.ToArray(), live, true);
        Check(channels.Single().Source.AbsoluteUri == "https://tv.amaderftp.com/live/news/index.m3u8?public=1" &&
            channels[0].GuideId == "12" && channels[0].Poster?.AbsolutePath == "/images/news.png", "TV public response retains HLS query, logo and guide ID");
        var rows = ProviderCatalog.Parse("""
          {"categories":[{"name":"Drama","movies":[{"title":"Demo","year":2026,"poster":"https://other.example/cover.jpg","file":"/film.mkv"},
           {"title":"Local","url":"file:///C:/private.avi"},{"title":"Bad","url":"javascript:alert()"}]}]}
          """u8.ToArray(), catalog, false);
        Check(rows.Single().Poster == null && rows[0].Matches("2026", "Drama"), "media feeds reject unsafe schemes and cross-origin covers");
        var prefs = Path.Combine(dir, "providers");
        var manual = servers with { Detect = false };
        Check(manual.Persist(prefs) && MediaServers.Load(prefs) == manual &&
            !(servers with { Movies = "https://example.org/list?key=secret" }).Persist(prefs) &&
            !File.ReadAllText(Path.Combine(prefs, MediaServers.FileName)).Contains("secret"),
            "provider settings remember detection choice and avoid saving custom queries");
        Check(MediaServers.LocalRoute(IPAddress.Parse("100.64.0.5")) &&
            MediaServers.LocalRoute(IPAddress.Parse("10.10.0.1")) && !MediaServers.LocalRoute(IPAddress.Parse("100.128.0.1")),
            "local and ISP shared addresses are distinguished from public DNS");
        string link = PairingQr.PairingLink("http://192.168.1.2:45555", "12345678");
        var bits = PairingQr.Encode(link);
        var payload = Encoding.ASCII.GetBytes(string.Concat(bits.Cast<bool>().Select(bit => bit ? "1" : "0")));
        // Independently encoded 29 × 29 Model 2 byte-mode symbol with level L and mask 0.
        Check(link == "http://192.168.1.2:45555/#12345678" && new Uri(link).PathAndQuery == "/" &&
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)) ==
                "E2506A99DA4CB5AD0F1497FDFA8D64B0C0E7D4A56A0DF277BF0341B814313510" &&
            PairingQr.Image(link).PixelWidth == 185, "local pairing QR matches an independent reference matrix and keeps the code out of the request URL");
        var paired = new PhoneRemote(_ => throw new InvalidOperationException("Pairing triggered a command."));
        Check(!paired.Execute("00000000", "pair") && paired.Execute(paired.Code, "pair"), "QR pairing validates the session code without changing playback");
    }
}
