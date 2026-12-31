using System.IO;

namespace CloudCoreMediaPlayer;

internal sealed class TvLibrary
{
    internal List<TvChannel> Channels { get; private set; } = [];
    internal List<TvChannel> Lineup { get; set; } = [];
    internal TvGuide Guide { get; set; } = new();
    internal bool Reconnect { get; set; } = true;
    internal bool Logos { get; set; }
    internal string Filter { get; set; } = "";
    internal string? Category { get; set; }
    internal bool OnlyFavourites { get; set; }
    private string? _favouritesFile;
    private readonly HashSet<string> _favourites = new(StringComparer.Ordinal);

    internal void SetChannels(List<TvChannel> channels)
    {
        Channels = Lineup = channels;
        Category = null;
        Filter = "";
        OnlyFavourites = false;
    }

    internal void LoadFavourites(string directory)
    {
        _favouritesFile = Path.Combine(directory, "tv-favourites.txt");
        try
        {
            if (new FileInfo(_favouritesFile) is not { Exists: true, Length: <= 1500000 }) return;
            foreach (string key in File.ReadLines(_favouritesFile).Take(20000))
                if (key.Length == 64 && key.All(Uri.IsHexDigit)) _favourites.Add(key);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal bool Favourite(TvChannel channel) => _favourites.Contains(channel.Key);

    internal bool Toggle(TvChannel channel)
    {
        if (!_favourites.Remove(channel.Key)) _favourites.Add(channel.Key);
        if (_favouritesFile == null) return true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_favouritesFile)!);
            var path = _favouritesFile + ".new";
            File.WriteAllLines(path, _favourites);
            File.Move(path, _favouritesFile, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal List<TvChannel> Visible() => Channels.Where(c =>
        (Category == null || c.Group.Equals(Category, StringComparison.OrdinalIgnoreCase)) &&
        (!OnlyFavourites || Favourite(c)) &&
        (Filter.Length == 0 || c.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase) ||
         c.Group.Contains(Filter, StringComparison.OrdinalIgnoreCase))).ToList();
}
