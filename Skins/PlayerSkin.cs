using System.IO;
using System.Text.Json;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

internal sealed record PlayerSkin(string Id, string Name)
{
    internal static readonly PlayerSkin Modern = new("modern", "Modern Glass Pro");
    internal static readonly PlayerSkin Gold = new("gold", "Black & Gold Premium");
    internal static readonly PlayerSkin Imported = new("wsz", "Imported Winamp");
    internal static readonly PlayerSkin[] Video =
    [
        Modern,
        Gold,
        new("classic", "WMP 9 Classic"),
        new("wmp10", "WMP 10"),
        new("dvd", "PowerDVD 11"),
        new("divx", "DivX Classic"),
        new("wmp11", "WMP 11"),
        new("wmp12", "WMP 12"),
        new("kmp", "KMPlayer Classic"),
        new("gom", "GOM Classic"),
        new("real", "RealPlayer"),
        new("custom", "Custom")
    ];
    internal static readonly PlayerSkin[] Audio =
    [
        Modern,
        Gold,
        new("winamp", "Winamp Classic"),
        new("ultra", "PowerMP3"),
        new("jukebox", "LCG Jukebox"),
        new("jet", "JetAudio"),
        new("aimp", "AIMP"),
        new("nokia", "N-Series"),
        new("walkman", "Walkman"),
        new("sony", "Sony Walkman Classic"),
        new("custom", "Custom")
    ];
    public static Brush Paint(string c)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
        brush.Freeze();
        return brush;
    }
}

internal sealed record SkinPreferences(string Video = "modern", string Audio = "modern", bool AudioHome = false)
{
    public PlayerSkin Resolve(bool? audio)
    {
        bool music = audio ?? AudioHome;
        if (music && Audio == "wsz") return PlayerSkin.Imported;
        return (music ? PlayerSkin.Audio : PlayerSkin.Video).FirstOrDefault(s => s.Id == (music ? Audio : Video)) ?? PlayerSkin.Modern;
    }

    public static string Location => Path.Combine(PlayerData.Root, "skins.json");

    // Earlier versions overwrote AudioHome on every video card click.
    // Version 2 records an independent empty-player choice. Keep the other
    // field names readable by older windows sharing the same settings file.
    private sealed record StoredSkins(string? Video, string? Audio, bool AudioHome, int Version = 1);

    public static bool TryLoad(string path, out SkinPreferences value)
    {
        value = new();
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length > 4096) return false;
            var p = JsonSerializer.Deserialize<StoredSkins>(file);
            if (p == null) return false;
            var choices = new SkinPreferences(p.Video ?? "modern", p.Audio ?? "modern");
            var audio = choices.Resolve(true);
            bool audioHome = p.AudioHome || (p.Version < 2 && audio != PlayerSkin.Modern);
            value = new(choices.Resolve(false).Id, audio.Id, audioHome);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
    }

    public static SkinPreferences Load(string path) => TryLoad(path, out var prefs) ? prefs : new();

    // Merge changes against the last save. A second player may have edited
    // the other media type since this dialog was opened.
    internal SkinPreferences Commit(string path, SkinPreferences original, bool videoTouched, bool audioTouched, bool homeTouched = false)
    {
        using var gate = new Mutex(false, @"Local\CloudCoreSoft.CCPlayer.SkinSave");
        try
        {
            if (!gate.WaitOne(1500)) throw new IOException("The skin settings are in use.");
        }
        catch (AbandonedMutexException) { }
        try
        {
            var latest = TryLoad(path, out var stored) ? stored : original;
            var result = new SkinPreferences(
                videoTouched ? Video : latest.Video,
                audioTouched ? Audio : latest.Audio,
                homeTouched || audioTouched ? AudioHome : latest.AudioHome);
            result.Save(path);
            if (!TryLoad(path, out var saved) || saved != result)
                throw new IOException("The new settings could not be verified.");
            return saved;
        }
        finally { gate.ReleaseMutex(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new StoredSkins(Video, Audio, AudioHome, 2)));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
