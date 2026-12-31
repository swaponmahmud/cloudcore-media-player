using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace CloudCoreMediaPlayer;

internal sealed partial class MediaShare : IDisposable
{
    private const string Device = "urn:schemas-upnp-org:device:MediaServer:1";
    private const string Contents = "urn:schemas-upnp-org:service:ContentDirectory:1";
    private const string Manager = "urn:schemas-upnp-org:service:ConnectionManager:1";
    private readonly string _id = "uuid:" + Guid.NewGuid().ToString();
    private readonly string _url;
    private readonly SafeFileHandle _file;
    private readonly long _length;
    private readonly string _mime;
    private readonly string _title;
    private readonly UdpClient _discovery = new(AddressFamily.InterNetwork);

    internal static string? Mime(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".mp4" or ".m4v" => "video/mp4", ".mkv" => "video/x-matroska", ".avi" => "video/x-msvideo",
        ".mpg" or ".mpeg" => "video/mpeg", ".ts" or ".m2ts" => "video/mp2t", ".mov" => "video/quicktime",
        ".wmv" => "video/x-ms-wmv", ".webm" => "video/webm", ".mp3" => "audio/mpeg", ".flac" => "audio/flac",
        ".aac" => "audio/aac", ".m4a" => "audio/mp4", ".ogg" => "audio/ogg", ".wav" => "audio/wav",
        _ => null
    };

    internal MediaShare(string path, LanAddress adapter, string url, CancellationToken token)
    {
        _url = url;
        _mime = Mime(path) ?? throw new InvalidDataException("Unsupported media type.");
        if (!MediaFiles.IsLocalPath(path)) throw new InvalidDataException("Choose a local file.");
        _title = Path.GetFileName(path);
        _file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous | FileOptions.RandomAccess);
        try
        {
            _length = RandomAccess.GetLength(_file);
            _discovery.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _discovery.Client.Bind(new IPEndPoint(IPAddress.Any, 1900));
            _discovery.JoinMulticastGroup(IPAddress.Parse("239.255.255.250"), adapter.Address);
            _ = Discover(adapter, token);
        }
        catch { Dispose(); throw; }
    }

    private async Task Discover(LanAddress adapter, CancellationToken token)
    {
        string[] targets = ["upnp:rootdevice", _id, Device, Contents, Manager];
        long last = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var packet = await _discovery.ReceiveAsync(token).ConfigureAwait(false);
                if (packet.Buffer.Length > 4096 || !adapter.Contains(packet.RemoteEndPoint.Address) ||
                    packet.RemoteEndPoint.Port < 1024 || Environment.TickCount64 - last < 50) continue;
                string[] text = Encoding.ASCII.GetString(packet.Buffer).Split("\r\n");
                if (text[0] != "M-SEARCH * HTTP/1.1" || !text.Any(x => x.StartsWith("MAN:", StringComparison.OrdinalIgnoreCase) &&
                    x.Contains("ssdp:discover", StringComparison.OrdinalIgnoreCase))) continue;
                string? st = text.FirstOrDefault(x => x.StartsWith("ST:", StringComparison.OrdinalIgnoreCase))?[3..].Trim();
                foreach (string target in targets.Where(t => t == st || st == "ssdp:all"))
                {
                    last = Environment.TickCount64;
                    string usn = _id + (target == _id ? "" : "::" + target);
                    string answer = $"HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=60\r\nDATE: {DateTime.UtcNow:R}\r\nEXT:\r\nLOCATION: {_url}/device.xml\r\nSERVER: Windows/10 UPnP/1.0 CCPlayer/3.0\r\nST: {target}\r\nUSN: {usn}\r\n\r\n";
                    await _discovery.SendAsync(Encoding.ASCII.GetBytes(answer), packet.RemoteEndPoint, token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { }
    }

    internal static (long From, long To)? Range(string? range, long length)
    {
        if (length < 1) return null;
        if (range == null) return (0, length - 1);
        if (!range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) || range[6..].Split('-') is not [var first, var last]) return null;
        if (first == "" && long.TryParse(last, out long suffix) && suffix > 0)
            return (Math.Max(0, length - suffix), length - 1);
        if (!long.TryParse(first, out long from) || from < 0 || from >= length) return null;
        long to = length - 1;
        if (last != "" && (!long.TryParse(last, out to) || to < from)) return null;
        return (from, Math.Min(length - 1, to));
    }

    internal async Task Serve(LanRequest req, Stream stream, CancellationToken token)
    {
        bool head = req.Method == "HEAD";
        if (req.Method is "GET" or "HEAD" && req.Path == "/media")
        {
            var requested = req.Headers.GetValueOrDefault("Range");
            if (Range(requested, _length) is not { } part)
            {
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */{_length}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), token);
                return;
            }
            string status = requested == null ? "200 OK" : "206 Partial Content";
            string extent = requested == null ? "" : $"Content-Range: bytes {part.From}-{part.To}/{_length}\r\n";
            string header = $"HTTP/1.1 {status}\r\nContent-Type: {_mime}\r\nAccept-Ranges: bytes\r\n{extent}Content-Length: {part.To - part.From + 1}\r\ntransferMode.dlna.org: Streaming\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(header), token);
            if (head) return;
            byte[] data = new byte[65536];
            for (long offset = part.From; offset <= part.To;)
            {
                int n = await RandomAccess.ReadAsync(_file, data.AsMemory(0, (int)Math.Min(data.Length, part.To - offset + 1)), offset, token);
                if (n <= 0) break;
                await stream.WriteAsync(data.AsMemory(0, n), token);
                offset += n;
            }
            return;
        }
        string? xml = (req.Method, req.Path) switch
        {
            ("GET" or "HEAD", "/device.xml") => DeviceXml(),
            ("GET" or "HEAD", "/content.xml") => Scpd(true),
            ("GET" or "HEAD", "/manager.xml") => Scpd(false),
            ("POST", "/content" or "/manager") => Soap(req.Body, req.Path == "/content", _url, _mime, _title, _length),
            _ => null
        };
        await LanService.Reply(stream, xml == null ? "404 Not Found" : "200 OK", "text/xml", xml ?? "", token, head);
    }

    public void Dispose()
    {
        _discovery.Dispose();
        _file.Dispose();
    }
}
