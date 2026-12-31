using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudCoreMediaPlayer;

internal sealed record AudioProfile(float[] Bands, float Preamp, bool Enabled, bool Boost, int Transition)
{
    internal static readonly Dictionary<string, float[]> Presets = new()
    {
        ["Flat"] = new float[10],
        ["Bass boost"] = [6,4,2,0,0,0,0,0,0,0],
        ["Rock"] = [5,3,-1,-3,-1,2,4,5,4,3],
        ["Pop"] = [-1,2,4,5,3,0,-1,-1,0,1],
        ["Jazz"] = [4,3,1,2,-2,-2,0,2,4,5],
        ["Cinema"] = [5,4,1,-1,2,4,2,1,3,1],
        ["Vocal"] = [-4,-2,-1,1,4,5,3,1,0,-2]
    };

    internal static AudioProfile? Read(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 4096) return null;
            var saved = JsonSerializer.Deserialize<AudioProfile>(file);
            return saved is { Bands.Length: 10, Transition: -1 or 0 or 2 or 4 or 6, Preamp: >= -12 and <= 12 }
                && saved.Bands.All(b => b is >= -12 and <= 12) ? saved : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}

internal sealed record Lyric(long Milliseconds, string Text)
{
    // LRC supports several timestamps per line and a file-wide millisecond offset.
    private static readonly Regex Stamp = new(@"\[([0-9]{1,4}):([0-5][0-9])(?:[.:]([0-9]{1,3}))?\]");
    internal static Lyric[] Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 2 * 1024 * 1024) throw new InvalidDataException("LRC file exceeds 2 MiB.");
        using var reader = new StreamReader(file);
        int offset = 0;
        var cues = new List<Lyric>();
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("[offset:", StringComparison.OrdinalIgnoreCase) && line.EndsWith(']') &&
                int.TryParse(line.AsSpan(8, line.Length - 9), out int shift)) offset = shift;
            var stamps = Stamp.Matches(line);
            if (stamps.Count == 0) continue;
            string text = Stamp.Replace(line, "").Trim();
            foreach (Match match in stamps)
            {
                int ms = int.Parse(match.Groups[3].Value.PadRight(3, '0'));
                cues.Add(new(int.Parse(match.Groups[1].Value) * 60000L + int.Parse(match.Groups[2].Value) * 1000 + ms, text));
                if (cues.Count > 50000) throw new InvalidDataException("Too many LRC cues.");
            }
        }
        return cues.OrderBy(c => c.Milliseconds).Select(c => c with { Milliseconds = c.Milliseconds - offset }).ToArray();
    }

    internal static int At(Lyric[] lyrics, long ms)
    {
        int low = 0, high = lyrics.Length;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (lyrics[middle].Milliseconds <= ms) low = middle + 1;
            else high = middle;
        }
        return low - 1;
    }
}
