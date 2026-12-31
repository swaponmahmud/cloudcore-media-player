using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;

namespace CloudCoreMediaPlayer;

public sealed record MediaItem(string Source, string Title)
{
    public bool IsLocal => MediaFiles.IsLocalPath(Source);
    public bool IsAudio => MediaFiles.IsAudioFile(IsLocal ? Source :
        Uri.TryCreate(Source, UriKind.Absolute, out var uri) ? uri.AbsolutePath : "");
    public bool IsMusicOnly => IsAudio && !Source.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase);
    public string Kind => !IsLocal || MediaFiles.IsPlaylist(Source)
        ? "LIVE" : Path.GetExtension(Source).TrimStart('.').ToUpperInvariant();
}

public static class MediaFiles
{
    private const int MaxItems = 10000;
    private const int MaxPlaylistBytes = 8 * 1024 * 1024;
    public static IReadOnlyList<string> AudioExtensions { get; }
    public static IReadOnlyList<string> VideoExtensions { get; }
    public static IReadOnlyList<string> PlaylistExtensions { get; }
    public static string Filter { get; }

    private static readonly HashSet<string> Audio;
    private static readonly HashSet<string> Video;

    static MediaFiles()
    {
        // The installer registers the same list, so every advertised format also opens here.
        using var input = typeof(MediaFiles).Assembly.GetManifestResourceStream("CloudCoreMediaPlayer.MediaFormats.txt")
            ?? throw new InvalidDataException("The embedded media format list is missing.");
        using var reader = new StreamReader(input, Encoding.ASCII);
        IReadOnlyList<string> ReadGroup(string name)
        {
            string? line = reader.ReadLine();
            if (line == null || !line.StartsWith(name + "=", StringComparison.Ordinal))
                throw new InvalidDataException($"Missing {name} formats.");
            return Array.AsReadOnly(line[(name.Length + 1)..].Split(','));
        }

        AudioExtensions = ReadGroup("Audio");
        VideoExtensions = ReadGroup("Video");
        PlaylistExtensions = ReadGroup("Playlist");
        Audio = new HashSet<string>(AudioExtensions, StringComparer.OrdinalIgnoreCase);
        Video = new HashSet<string>(VideoExtensions, StringComparer.OrdinalIgnoreCase);

        static string Patterns(IEnumerable<string> formats) => string.Join(";", formats.Select(e => "*" + e));
        string video = Patterns(VideoExtensions), audio = Patterns(AudioExtensions), lists = Patterns(PlaylistExtensions);
        Filter = $"Media and playlists|{video};{audio};{lists}|Video|{video}|Audio|{audio}|Playlists|{lists}";
    }

    internal static bool IsAudioFile(string path) => Audio.Contains(Path.GetExtension(path));

    internal static bool IsPlaylist(string path) =>
        PlaylistExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // Only drive-absolute paths are local. Never probe network shares or device paths from a playlist.
    internal static bool IsLocalPath(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
        path[2] is '\\' or '/' && !path.AsSpan(2).Contains(':');

    public static bool TryStream(string source, [NotNullWhen(true)] out MediaItem? item)
    {
        item = null;
        if (string.IsNullOrWhiteSpace(source)) return false;
        source = source.Trim();
        if (source.Any(char.IsControl) || source.Contains('\\') ||
            !Uri.TryCreate(source, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https" or "rtsp" or "udp") ||
            string.IsNullOrEmpty(uri.Host) || uri.Port == 0 ||
            (uri.Scheme == "udp" && uri.Port < 1)) return false;

        // URLs may contain passwords, private paths or signed query strings.
        item = new MediaItem(source, uri.Host);
        return true;
    }

    public static IReadOnlyList<MediaItem> Expand(IEnumerable<string> sources, string? workingDirectory = null)
    {
        var items = new List<MediaItem>();
        foreach (string raw in sources)
        {
            if (items.Count >= MaxItems) break;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string source = raw.Trim().Trim('"');
            if (TryStream(source, out var stream))
            {
                items.Add(stream);
                continue;
            }

            try
            {
                string? path = ResolvePath(source, workingDirectory ?? Environment.CurrentDirectory);
                if (path is null) continue;
                if (Directory.Exists(path))
                {
                    // Skip saved playlists alongside the tracks to avoid importing the same folder twice.
                    foreach (var file in Directory.EnumerateFiles(path)
                                 .Where(IsMedia).Take(MaxItems - items.Count).Order(StringComparer.OrdinalIgnoreCase))
                        items.Add(Local(file));
                }
                else if (File.Exists(path))
                {
                    if (IsPlaylist(path)) ReadPlaylist(path, items);
                    else if (IsMedia(path)) items.Add(Local(path));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // A stale or inaccessible entry should not discard the rest of the drop.
            }
        }
        return items;
    }

    private static bool IsMedia(string path) => IsAudioFile(path) || Video.Contains(Path.GetExtension(path));
    private static MediaItem Local(string path) => new(path, Path.GetFileNameWithoutExtension(path));

    private static string? ResolvePath(string source, string directory)
    {
        if (source.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(source, UriKind.Absolute, out var file) && file.IsFile && !file.IsUnc)
            source = file.LocalPath;
        if (string.IsNullOrWhiteSpace(source) || source.Any(char.IsControl) ||
            ((source.Contains(':') || Path.IsPathRooted(source)) && !IsLocalPath(source))) return null;
        var path = Path.GetFullPath(source, directory);
        return IsLocalPath(path) ? path : null;
    }

    private static bool IsHlsTag(string line) =>
        line.StartsWith("#EXT-X-TARGETDURATION:", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("#EXT-X-MEDIA-SEQUENCE:", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("#EXT-X-I-FRAME-STREAM-INF:", StringComparison.OrdinalIgnoreCase);

    // An exported queue can include a local HLS manifest. Probe its header only, never recurse.
    private static bool HasHlsHeader(string path)
    {
        try
        {
            using var input = File.OpenRead(path);
            using var reader = new StreamReader(input, Encoding.UTF8);
            Span<char> header = stackalloc char[4096];
            var length = reader.ReadBlock(header);
            foreach (var line in header[..length].EnumerateLines())
                if (IsHlsTag(line.Trim().ToString())) return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return false;
    }

    private static void ReadPlaylist(string path, List<MediaItem> items)
    {
        using var input = File.OpenRead(path);
        if (input.Length > MaxPlaylistBytes) return;
        using var reader = new StreamReader(input, Encoding.UTF8);
        var lines = new List<string>();
        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            // A single HLS presentation can contain thousands of segments and alternate renditions.
            if (IsHlsTag(line))
            {
                items.Add(Local(path));
                return;
            }
            if (line[0] != '#' || line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
                lines.Add(line);
            if (lines.Count >= MaxItems * 2) break;
        }

        string directory = Path.GetDirectoryName(path)!;
        string? title = null;
        foreach (string line in lines)
        {
            if (items.Count >= MaxItems) break;
            if (line[0] == '#')
            {
                bool quoted = false;
                title = null;
                for (int i = 0; i < line.Length; i++)
                {
                    if (line[i] == '"') quoted = !quoted;
                    if (quoted || line[i] != ',') continue;
                    title = line[(i + 1)..].Trim();
                    break;
                }
                continue;
            }
            MediaItem? item;
            if (!TryStream(line, out item))
            {
                string? file = ResolvePath(line, directory);
                if (file != null && File.Exists(file) && (IsMedia(file) ||
                    (IsPlaylist(file) && !file.Equals(path, StringComparison.OrdinalIgnoreCase) && HasHlsHeader(file))))
                    item = Local(file);
            }
            if (item != null)
                items.Add(string.IsNullOrWhiteSpace(title) ? item : item with { Title = title });
            title = null;
        }
    }

    public static void Save(string path, IEnumerable<MediaItem> items)
    {
        path = Path.GetFullPath(path);
        if (!IsPlaylist(path)) throw new IOException("Choose an .m3u or .m3u8 playlist file.");
        var lines = new List<string> { "#EXTM3U" };
        foreach (var item in items)
        {
            if (item.Source.Equals(path, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a different name to keep the source stream intact.");
            if (item.Source.Any(char.IsControl) ||
                (!item.IsLocal && !TryStream(item.Source, out _)))
                throw new InvalidDataException("Invalid playlist source.");
            lines.Add("#EXTINF:-1," + item.Title.ReplaceLineEndings(" "));
            lines.Add(item.Source);
        }
        string temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        try
        {
            File.WriteAllLines(temp, lines, new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
