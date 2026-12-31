using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;

namespace CloudCoreMediaPlayer;

internal sealed class LibrarySource
{
    private readonly string _protocol, _server, _user, _password, _folder;
    private readonly int _port;
    private string Share => @"\\" + _server + _folder.Replace('/', '\\');
    private const int Limit = 5000;

    internal LibrarySource(string protocol, string host, string port, string folder, string user, string password)
    {
        _protocol = protocol;
        _server = host.Trim();
        _user = user.Trim();
        _password = password;
        _folder = "/" + folder.Trim().Replace('\\', '/').Trim('/') + "/";
        if (_folder == "//") _folder = "/";
        if (_server.Length is 0 or > 253 || _server[0] == '-' || !_server.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') ||
            Uri.CheckHostName(_server) is not (UriHostNameType.Dns or UriHostNameType.IPv4) ||
            _folder.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(x => !SafeName(x)) ||
            _user.Any(char.IsControl) || password.Any(char.IsControl))
            throw new InvalidDataException("Check the server name and remote folder. Enter a host without a protocol or port.");
        if (_protocol == "SMB")
        {
            if (_folder == "/") throw new InvalidDataException("Enter the share name and optional folder.");
            return;
        }
        if (!int.TryParse(port, out _port) || _port is < 1 or > 65535) throw new InvalidDataException("Enter a valid port.");
        if (_protocol == "SFTP" && (_user.Length == 0 || _user[0] == '-' || !_user.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-')))
            throw new InvalidDataException("Enter an OpenSSH username.");
        if (_protocol == "FTP" && (_user != "" || _password != ""))
            throw new InvalidDataException("Plain FTP is anonymous. Use FTPS for passwords.");
    }

    internal static bool SafeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 240 || name.TrimEnd(' ', '.') != name ||
            name.Any(char.IsControl) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.IndexOfAny(['[', ']', '*', '?', '"', '\\', '/', ':']) >= 0) return false;
        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3]));
    }

    internal static bool Playable(string name) => SafeName(name) && (MediaFiles.IsAudioFile(name) ||
        MediaFiles.VideoExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase));

    internal async Task<string[]> List(CancellationToken token)
    {
        IEnumerable<string> lines;
        if (_protocol == "SMB")
        {
            lines = Directory.EnumerateFiles(Share).Take(Limit).Select(f => Path.GetFileName(f)!);
        }
        else if (_protocol == "SFTP") lines = (await Sftp(null, null, token)).Split('\n');
        else
        {
            var entries = new List<string>();
            await Ftp(null, async stream =>
            {
                using var input = new StreamReader(stream);
                while (entries.Count < Limit && await input.ReadLineAsync(token) is { } line)
                {
                    entries.Add(Path.GetFileName(line));
                    if (line.Length > 4096) throw new IOException();
                }
            }, token);
            lines = entries;
        }
        return lines.Select(line => line.TrimEnd('\r')).Where(Playable).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal async Task<string> Save(string name, string destination, CancellationToken token)
    {
        if (!Playable(name) || !MediaFiles.IsLocalPath(destination)) throw new InvalidDataException("Choose a media file and a local destination.");
        string target = Path.Combine(destination, name);
        if (File.Exists(target)) throw new InvalidDataException("That file already exists. Select a different folder.");
        string temp = Directory.CreateTempSubdirectory("CC-Library-").FullName;
        string partial = Path.Combine(temp, "transfer");
        try
        {
            if (_protocol == "SFTP") await Sftp(name, temp, token);
            else
            {
                await using var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                if (_protocol == "SMB")
                {
                    await using var input = File.OpenRead(Path.Combine(Share, name));
                    await input.CopyToAsync(output, token);
                }
                else await Ftp(name, input => input.CopyToAsync(output, token), token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(partial, target);
            return target;
        }
        finally
        {
            try { File.Delete(partial); Directory.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // .NET's built-in FTP client supports explicit TLS. No passwords cross a process boundary.
    private async Task Ftp(string? name, Func<Stream, Task> action, CancellationToken token)
    {
        var address = new UriBuilder("ftp", _server, _port) { Path = string.Join("/", (_folder + name).Split('/').Select(Uri.EscapeDataString)) };
#pragma warning disable SYSLIB0014
        var request = (FtpWebRequest)WebRequest.Create(address.Uri);
#pragma warning restore SYSLIB0014
        request.Method = name == null ? WebRequestMethods.Ftp.ListDirectory : WebRequestMethods.Ftp.DownloadFile;
        request.EnableSsl = _protocol == "FTPS";
        request.UsePassive = true;
        request.KeepAlive = false;
        request.Proxy = null;
        request.Credentials = _user.Length == 0 ? new NetworkCredential("anonymous", "anonymous@") : new NetworkCredential(_user, _password);
        using var stop = token.Register(request.Abort);
        using var response = await request.GetResponseAsync();
        await action(response.GetResponseStream());
    }

    private async Task<string> Sftp(string? name, string? folder, CancellationToken token)
    {
        string exe = Path.Combine(Environment.SystemDirectory, "OpenSSH", "sftp.exe");
        if (!File.Exists(exe)) throw new InvalidDataException("SFTP requires the Windows OpenSSH Client optional feature.");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = folder ?? Environment.SystemDirectory,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in new[] { "-F", "NUL", "-b", "-", "-P", _port.ToString(), "-o", "BatchMode=yes",
            "-o", "StrictHostKeyChecking=yes", "-o", "ConnectTimeout=15", _user + "@" + _server }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException();
        using var stop = token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
        await process.StandardInput.WriteLineAsync($"cd \"{_folder}\"");
        await process.StandardInput.WriteLineAsync(name == null ? "ls -1" : $"get \"./{name}\" transfer");
        process.StandardInput.Close();
        await process.WaitForExitAsync(token);
        await stderr;
        if (process.ExitCode != 0) throw new InvalidDataException("Check OpenSSH key authentication, the trusted host key, folder and permissions.");
        return string.Join('\n', (await stdout).Split('\n').Take(Limit));
    }
}
