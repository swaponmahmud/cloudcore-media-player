using System.IO;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal sealed record ComponentReceipt(string Id, string Version, string Sha256, Dictionary<string, string> Files);

internal sealed class ComponentStore(string profile, ComponentSource source)
{
    private readonly string _root = Path.Combine(profile, "Components");
    private const string Receipt = "CCPlayer-component.json";
    private const string AutoValue = "CloudCoreSoft CC Player managed components 1";

    private string Folder(ComponentSpec item) => Path.Combine(_root, item.Id);
    internal string Entry(ComponentSpec item) => Path.Combine(Folder(item), item.Entry);

    private static void CheckPath(string path)
    {
        if (!MediaFiles.IsLocalPath(path)) throw new InvalidDataException("Choose a local CC Player profile.");
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Component folders and files cannot be links.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private void CheckRoot()
    {
        CheckPath(profile);
        CheckPath(_root);
    }

    internal bool AutoUpdates
    {
        get
        {
            CheckRoot();
            var path = Path.Combine(_root, "auto-updates");
            CheckPath(path);
            return File.Exists(path) && new FileInfo(path).Length < 256 && File.ReadAllText(path) == AutoValue;
        }
        set
        {
            if (AutoUpdates == value) return;
            string path = Path.Combine(_root, "auto-updates");
            if (value)
            {
                Directory.CreateDirectory(_root);
                using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None));
                output.Write(AutoValue);
            }
            else File.Delete(path);
        }
    }

    // No path from a receipt is used until it matches a fixed allowlist, including letter case.
    internal ComponentReceipt? Read(ComponentSpec item)
    {
        CheckRoot();
        string folder = Folder(item);
        CheckPath(folder);
        if (!Directory.Exists(folder)) return null;
        string path = Path.Combine(folder, Receipt);
        CheckPath(path);
        // A user may keep unrelated files in the folder after uninstall. Never adopt or replace it.
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > 16384) throw NotManaged();
        var saved = JsonSerializer.Deserialize<ComponentReceipt>(File.ReadAllBytes(path));
        if (saved == null || saved.Id != item.Id || !ComponentCatalog.ValidVersion(saved.Version) ||
            !ComponentCatalog.ValidDigest(saved.Sha256) || saved.Files == null ||
            (saved.Version == item.Version && !saved.Sha256.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase)) ||
            item.Required.Any(name => !saved.Files.ContainsKey(name)) ||
            saved.Files.Any(pair => !item.Files.Contains(pair.Key, StringComparer.Ordinal) ||
                !ComponentCatalog.ValidDigest(pair.Value))) throw NotManaged();
        foreach (string name in saved.Files.Keys)
        {
            string file = Path.Combine(folder, name);
            CheckPath(Path.GetDirectoryName(file)!);
            CheckPath(file);
            if (!File.Exists(file)) throw NotManaged();
        }
        return saved;
    }

    private static InvalidDataException NotManaged() => new(
        "The component folder contains unrecognized or modified files. Move it to a safe location and retry.");

    private static async Task<string> FileHash(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
    }

    private async Task VerifyFiles(ComponentSpec item, ComponentReceipt receipt, bool replacing, CancellationToken token)
    {
        string folder = Folder(item);
        if (replacing)
        {
            var own = receipt.Files.Keys.Select(name => Path.GetFullPath(Path.Combine(folder, name)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            own.Add(Path.Combine(folder, Receipt));
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                CheckPath(path);
                if (own.Contains(path)) continue;
                if (Path.GetFileName(path) != "models" || !Directory.Exists(path) ||
                    Directory.EnumerateFileSystemEntries(path).Any(p => !own.Contains(p))) throw NotManaged();
            }
        }
        foreach (var (file, expected) in receipt.Files)
        {
            string hash = await FileHash(Path.Combine(folder, file), token).ConfigureAwait(false);
            if (!hash.Equals(expected, StringComparison.OrdinalIgnoreCase)) throw NotManaged();
        }
    }

    // Never recurse when removing a package. Unrelated files and folders are preserved.
    private static void DeleteKnown(string folder, IEnumerable<string> files)
    {
        CheckPath(folder);
        foreach (var file in files)
        {
            string path = Path.Combine(folder, file);
            CheckPath(Path.GetDirectoryName(path)!);
            CheckPath(path);
            File.Delete(path);
        }
        string models = Path.Combine(folder, "models");
        if (files.Any(name => name.StartsWith("models/", StringComparison.Ordinal)) &&
            Directory.Exists(models) && !Directory.EnumerateFileSystemEntries(models).Any()) Directory.Delete(models);
        File.Delete(Path.Combine(folder, Receipt));
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }

    internal async Task RemoveAsync(ComponentSpec item, CancellationToken token)
    {
        var receipt = Read(item) ?? throw NotManaged();
        await VerifyFiles(item, receipt, false, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        DeleteKnown(Folder(item), receipt.Files.Keys);
    }

    private static async Task ExtractAsync(Stream package, string folder, ComponentSpec item,
        List<string> created, CancellationToken token)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, true);
        if (zip.Entries.Count > 4096) throw new InvalidDataException("Too many archive entries.");
        long remaining = 750_000_000;
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string path = entry.FullName.Replace('\\', '/');
            if (path.StartsWith('/') || path.Contains(':') || path.Split('/').Contains(".."))
                throw new InvalidDataException("Unsafe archive path.");
            // Only create known file names. Never use an archive-controlled directory name.
            string? file = item.Files.SingleOrDefault(f => path.Equals(f, StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith("/" + f, StringComparison.OrdinalIgnoreCase));
            if (file == null) continue;
            if (created.Contains(file) || entry.Length <= 0 || entry.Length > remaining)
                throw new InvalidDataException("Unexpected archive entry size or duplicate file.");
            remaining -= entry.Length;
            string target = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            CheckPath(Path.GetDirectoryName(target)!);
            using var stream = entry.Open();
            await using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created.Add(file);
                byte[] buffer = new byte[131072];
                long size = 0;
                int read;
                while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    size += read;
                    if (size > entry.Length) throw new InvalidDataException("Excess archive data.");
                    await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                }
                if (size != entry.Length) throw new InvalidDataException("Truncated component file.");
            }
            if (file.EndsWith(".exe") || file.EndsWith(".dll"))
            {
                using var binary = new PEReader(File.OpenRead(target));
                if (binary.PEHeaders.CoffHeader.Machine != Machine.Amd64)
                    throw new InvalidDataException("Expected an x64 Windows component.");
            }
        }
        if (item.Required.Any(name => !created.Contains(name))) throw new InvalidDataException("Incomplete component archive.");
    }

    internal async Task InstallAsync(ComponentSpec item, IProgress<ComponentProgress>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var old = Read(item);
        if (old == null && Directory.Exists(Folder(item))) throw NotManaged();
        if (old != null && !ComponentCatalog.Newer(item.Version, old.Version))
            throw new InvalidDataException("This version or a newer one is already installed.");
        Directory.CreateDirectory(_root);
        string stage = Path.Combine(_root, "pending-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        CheckPath(stage);
        string download = Path.Combine(stage, "package.part");
        List<string> files = [];
        try
        {
            await using (var package = new FileStream(download, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 131072, FileOptions.Asynchronous))
            {
                await source.DownloadAsync(item, package, progress, token).ConfigureAwait(false);
                progress?.Report(new("Preparing " + item.Name));
                if (item.Archive) await ExtractAsync(package, stage, item, files, token).ConfigureAwait(false);
            }
            if (item.Archive) File.Delete(download);
            else
            {
                File.Move(download, Path.Combine(stage, item.Entry));
                files.Add(item.Entry);
            }
            var hashes = new Dictionary<string, string>();
            foreach (var file in files)
                hashes.Add(file, await FileHash(Path.Combine(stage, file), token).ConfigureAwait(false));
            var receipt = new ComponentReceipt(item.Id, item.Version, item.Sha256, hashes);
            await using (var stream = new FileStream(Path.Combine(stage, Receipt), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await JsonSerializer.SerializeAsync(stream, receipt, cancellationToken: token).ConfigureAwait(false);
            if (old != null) await VerifyFiles(item, old, true, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            // Stage beside the destination on the same volume. Keep the old version until the new one is complete.
            string final = Folder(item), backup = Path.Combine(_root, "previous-" + Guid.NewGuid().ToString("N"));
            if (old != null) Directory.Move(final, backup);
            try { Directory.Move(stage, final); }
            catch
            {
                if (old != null) Directory.Move(backup, final);
                throw;
            }
            if (old != null)
            {
                try { DeleteKnown(backup, old.Files.Keys); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
            }
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                try { DeleteKnown(stage, [.. files, "package.part"]); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
            }
        }
    }
}
