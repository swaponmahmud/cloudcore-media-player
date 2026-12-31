using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace CloudCoreMediaPlayer;

// Keep the verified file open without write/delete sharing until Windows has started setup.
internal sealed class UpdateInstaller : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("CCPlayer-Update-").FullName;
    private string InstallerPath => Path.Combine(_directory, "Setup.exe");
    private FileStream? _verified;
    private bool _started;

    internal async Task PrepareAsync(GitHubUpdates client, PlayerUpdate update, IProgress<int>? progress,
        CancellationToken token, IProgress<int>? retrying = null)
    {
        string path = InstallerPath;
        await client.DownloadAsync(update, path, progress, token, retrying).ConfigureAwait(false);
        // Retain the Windows Internet zone and the normal ShellExecute safety prompts.
        await File.WriteAllTextAsync(path + ":Zone.Identifier",
            $"[ZoneTransfer]\r\nZoneId=3\r\nHostUrl={update.Download}\r\n", token).ConfigureAwait(false);
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        try
        {
            await VerifyAsync(file, update, token).ConfigureAwait(false);
            _verified = file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static async Task VerifyAsync(FileStream file, PlayerUpdate update, CancellationToken token)
    {
        var digest = await SHA256.HashDataAsync(file, token).ConfigureAwait(false);
        if (file.Length != update.Size || !update.Sha256.Equals(Convert.ToHexString(digest), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The installer changed after the download. Please retry.");
        var app = typeof(UpdateInstaller).Assembly;
        var info = FileVersionInfo.GetVersionInfo(file.Name);
        if (info.CompanyName != app.GetCustomAttribute<AssemblyCompanyAttribute>()!.Company ||
            info.ProductName != app.GetCustomAttribute<AssemblyProductAttribute>()!.Product ||
            info.OriginalFilename != "CloudCoreMediaPlayerSetup.exe" ||
            new Version(info.ProductMajorPart, info.ProductMinorPart, info.ProductBuildPart) != update.Version ||
            new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != update.Version)
            throw new InvalidDataException("The downloaded file does not match the advertised CC Player installer.");
    }

    internal void SaveVerifiedCopy(string destination)
    {
        if (_verified is null || _started) throw new InvalidOperationException();
        File.Copy(InstallerPath, destination, false);
    }

    internal void Start()
    {
        if (_verified is null || _started) throw new InvalidOperationException();
        using var setup = Process.Start(new ProcessStartInfo(InstallerPath)
        {
            UseShellExecute = true, WorkingDirectory = _directory
        }) ?? throw new InvalidOperationException();
        _started = true;
    }

    public void Dispose()
    {
        _verified?.Dispose();
        _verified = null;
        if (_started) return; // The bootstrapper may still need its original source.
        try
        {
            File.Delete(InstallerPath);
            Directory.Delete(_directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
