using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace CloudCoreMediaPlayer;

internal sealed record LanAddress(IPAddress Address, IPAddress Mask)
{
    public override string ToString() => Address.ToString();
    internal static bool Private(IPAddress ip) => ip.GetAddressBytes() is [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _];
    internal bool Contains(IPAddress ip)
    {
        if (!Private(ip)) return false;
        var local = Address.GetAddressBytes();
        var mask = Mask.GetAddressBytes();
        var other = ip.GetAddressBytes();
        return Enumerable.Range(0, 4).All(i => (mask[i] & local[i]) == (mask[i] & other[i]));
    }

    internal static List<LanAddress> Available() =>
        NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
        .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
        .Where(entry => Private(entry.Address) && !entry.IPv4Mask.Equals(IPAddress.Any))
        .Select(entry => new LanAddress(entry.Address, entry.IPv4Mask)).Distinct().ToList();
}

internal sealed record LanRequest(string Method, string Path, Dictionary<string, string> Headers, string Body)
{
    internal static async Task<LanRequest?> Read(Stream stream, CancellationToken token)
    {
        byte[] data = new byte[24576];
        int count = 0, header;
        while ((header = data.AsSpan(0, count).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (count >= data.Length) return null;
            int n = await stream.ReadAsync(data.AsMemory(count), token);
            if (n == 0) return null;
            count += n;
        }
        if (header > 8192) return null;
        string[] lines = Encoding.ASCII.GetString(data, 0, header).Split("\r\n");
        var start = lines[0].Split(' ');
        if (start is not ["POST" or "GET" or "HEAD", _, "HTTP/1.1" or "HTTP/1.0"]) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon <= 0 || !headers.TryAdd(line[..colon].Trim(), line[(colon + 1)..].Trim())) return null;
        }
        if (headers.ContainsKey("Transfer-Encoding") || !int.TryParse(headers.GetValueOrDefault("Content-Length", "0"), out int size)
            || size < 0 || size > data.Length - header - 4) return null;
        int missing = header + 4 + size - count;
        if (missing > 0) await stream.ReadExactlyAsync(data.AsMemory(count, missing), token);
        return new LanRequest(start[0], start[1], headers, Encoding.UTF8.GetString(data, header + 4, size));
    }
}

// One feature per listener. Remote control never has a file mapping. Sharing never enables player commands.
internal sealed class LanService : IDisposable
{
    private readonly TcpListener _server;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _capacity = new(8);
    private readonly LanAddress _local;
    private readonly PhoneRemote? _remote;
    private readonly MediaShare? _share;
    internal string Url { get; }
    internal bool Stopped => _stop.IsCancellationRequested;

    internal LanService(LanAddress local, PhoneRemote? remote, string? path)
    {
        if ((remote == null) == (path == null)) throw new ArgumentException("Choose one service.");
        _local = local;
        _remote = remote;
        _server = new TcpListener(local.Address, 0);
        _server.Start(8);
        Url = $"http://{_server.LocalEndpoint}";
        try
        {
            if (path != null) _share = new MediaShare(path, local, Url, _stop.Token);
            _ = Listen(_stop.Token);
        }
        catch { Dispose(); throw; }
    }

    private async Task Listen(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var client = await _server.AcceptTcpClientAsync(token).ConfigureAwait(false);
                if (client.Client.RemoteEndPoint is not IPEndPoint peer || !_local.Contains(peer.Address) || !_capacity.Wait(0))
                { client.Dispose(); continue; }
                _ = Serve(client, token);
            }
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException)
        { if (!token.IsCancellationRequested) Dispose(); }
    }

    private async Task Serve(TcpClient client, CancellationToken token)
    {
        using (client)
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var stream = client.GetStream();
            var req = await LanRequest.Read(stream, timeout.Token);
            if (req == null) return;
            if (_share != null)
            {
                timeout.CancelAfter(TimeSpan.FromHours(12));
                await _share.Serve(req, stream, timeout.Token);
                return;
            }
            if (!string.Equals(req.Headers.GetValueOrDefault("Host"), Url[7..], StringComparison.OrdinalIgnoreCase) ||
                (req.Headers.TryGetValue("Origin", out var origin) && origin != Url)) return;
            if (req.Method == "GET" && req.Path == "/")
                await Reply(stream, "200 OK", "text/html", PhoneRemote.Page, timeout.Token);
            else
            {
                bool ok = req.Method == "POST" && req.Path == "/control" &&
                    _remote!.Execute(req.Headers.GetValueOrDefault("X-CC-Pair", ""), req.Body);
                await Reply(stream, ok ? "200 OK" : "403 Forbidden", "text/plain", ok ? "OK" : "Denied", timeout.Token);
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or SocketException or UnauthorizedAccessException or ArgumentException) { }
        finally { _capacity.Release(); }
    }

    internal static async Task Reply(Stream stream, string status, string type, string body, CancellationToken token, bool head = false)
    {
        byte[] data = Encoding.UTF8.GetBytes(body);
        string headers = $"HTTP/1.1 {status}\r\nContent-Type: {type}; charset=utf-8\r\nConnection: close\r\nCache-Control: no-store\r\nX-Frame-Options: DENY\r\nX-Content-Type-Options: nosniff\r\nContent-Length: {data.Length}\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), token);
        if (!head) await stream.WriteAsync(data, token);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _server.Stop();
        _share?.Dispose();
    }
}

internal sealed class PhoneRemote(Action<string> perform)
{
    internal string Code { get; } = RandomNumberGenerator.GetInt32(10000000, 100000000).ToString(System.Globalization.CultureInfo.InvariantCulture);
    private readonly long _expires = Environment.TickCount64 + 2 * 3600000;
    private long _blockedUntil, _last;
    private int _failed;
    private readonly object _gate = new();
    internal bool Expired => Environment.TickCount64 >= _expires;

    internal bool Execute(string code, string command)
    {
        lock (_gate)
        {
            long now = Environment.TickCount64;
            if (Expired || now < _blockedUntil || command is not ("pair" or "toggle" or "previous" or "next" or "louder" or "quieter" or "mute" or "back" or "forward")) return false;
            if (code.Length != 8 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(Code)))
            {
                if (++_failed >= 5) { _blockedUntil = now + 60000; _failed = 0; }
                return false;
            }
            if (now - _last < 150) return false;
            _last = now;
            _failed = 0;
            if (command != "pair") perform(command);
            return true;
        }
    }

    internal const string Page = """
        <!doctype html><html lang="en"><meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1">
        <title>CC Player remote</title>
        <style>
        body{background:#101927;color:#edf4fc;font:17px system-ui;margin:2em auto;padding:0 1em;max-width:26em}
        h1{font-size:1.6em}main{display:grid;grid-template-columns:1fr 1fr;gap:12px}
        input,button{font:inherit;padding:1em;border:0;border-radius:12px;min-width:0}
        button{background:#24384e;color:inherit}button:active{background:#426783}
        input,button:first-of-type,p{grid-column:span 2}button:first-of-type{background:#58e6cb;color:#031a1c;font-weight:bold}
        input{letter-spacing:.2em}p{color:#afc8de}
        </style><h1>CC Player remote</h1><main>
        <input id="pin" aria-label="Pairing code" type="password" inputmode="numeric" maxlength="8" autocomplete="off" placeholder="8-digit code">
        <button value="toggle">Play / Pause</button><button value="previous">Previous</button><button value="next">Next</button>
        <button value="back">−10 seconds</button><button value="forward">+10 seconds</button>
        <button value="quieter">Volume −</button><button value="louder">Volume +</button>
        <button value="mute">Mute</button><button id="forget">Forget code</button>
        <p role="status">Enter the code on your PC, then choose a control.</p></main>
        <script>
        const pin=document.querySelector('input'),msg=document.querySelector('p');
        async function send(command) {
          const r=await fetch('/control',{method:'POST',headers:{'X-CC-Pair':pin.value},body:command});
          return r.ok;
        }
        if(/^#[0-9]{8}$/.test(location.hash)){
          pin.value=location.hash.slice(1);
          history.replaceState(null,'',location.pathname);
          send('pair').then(ok=>msg.textContent=ok?'Paired · Choose a control.':'Pairing failed. Check the code on your PC.')
            .catch(()=>msg.textContent='Remote unavailable. Check the PC connection.');
        }
        for(const b of document.querySelectorAll('button'))b.onclick=async()=>{
          if(!b.value){pin.value='';msg.textContent='Code cleared.';return}
          if(!/^[0-9]{8}$/.test(pin.value)){msg.textContent='Enter the 8-digit pairing code.';return}
          try{
            msg.textContent=await send(b.value)?'Sent · '+b.textContent:'Check the code. After five failures wait one minute.';
          }catch{msg.textContent='Remote offline. Check the PC and Wi-Fi connection.'}
        }
        </script></html>
        """;
}
