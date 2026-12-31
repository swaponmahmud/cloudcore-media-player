using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Input;

namespace CloudCoreMediaPlayer;

internal sealed class PlayerData
{
    internal static readonly bool Portable = File.Exists(Path.Combine(AppContext.BaseDirectory, "CCPlayer.portable"));
    internal static string Root => Portable ? Path.Combine(AppContext.BaseDirectory, "Profile")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CloudCoreSoft", "CC Player");
    private static string Location => Path.Combine(Root, "player.json");
    public bool AutoNext { get; set; } = true;
    public bool KeepQueue { get; set; } = true;
    public bool KeepHistory { get; set; } = true;
    public bool KeepVolume { get; set; } = true;
    public int Volume { get; set; } = 75;
    public bool Mute { get; set; }
    public bool Tray { get; set; }
    public bool Bangla { get; set; }
    public bool UpdateAlerts { get; set; }
    public bool PreviewUpdates { get; set; } = true;
    public DateTime LastChecked { get; set; }
    public string? LastSelection { get; set; }
    public List<string> Queue { get; set; } = [];
    public List<string> Recent { get; set; } = [];
    public Dictionary<string,string> Keys { get; set; } = [];
    public string AudioLanguage { get; set; } = "";
    public string SubtitleLanguage { get; set; } = "";
    public string SubtitleFont { get; set; } = "Nirmala UI";
    public string SubtitleColor { get; set; } = "#FFFFFF";
    public string SubtitleEncoding { get; set; } = "UTF-8";
    public int SubtitleSize { get; set; } = 26;
    public int SubtitleHeight { get; set; } = 10;
    public string Whisper { get; set; } = "";
    public string Model { get; set; } = "";
    public string Ffmpeg { get; set; } = "";
    public string TranslationServer { get; set; } = "http://127.0.0.1:5000/translate";
    public string SubtitleServer { get; set; } = "";

    internal static PlayerData Load(string? location = null)
    {
        try
        {
            using var f = File.OpenRead(location ?? Location);
            if (f.Length > 8 * 1024 * 1024) return new();
            var p = JsonSerializer.Deserialize<PlayerData>(f) ?? new();
            p.Recent = (p.Recent ?? []).Where(Local).Take(100).ToList();
            p.Queue = (p.Queue ?? []).Where(Local).Take(10000).ToList();
            p.Keys ??= [];
            p.Volume = Math.Clamp(p.Volume, 0, 200);
            p.SubtitleSize = Math.Clamp(p.SubtitleSize, 12, 64);
            p.SubtitleHeight = Math.Clamp(p.SubtitleHeight, 0, 85);
            p.SubtitleFont = !string.IsNullOrWhiteSpace(p.SubtitleFont) ? p.SubtitleFont : "Nirmala UI";
            if (!System.Text.RegularExpressions.Regex.IsMatch(p.SubtitleColor ?? "", @"\A#[0-9a-fA-F]{6}\z")) p.SubtitleColor = "#FFFFFF";
            return p;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    internal static bool Local(string? path) => !string.IsNullOrWhiteSpace(path) && path.Length <= 32767 &&
        MediaFiles.IsLocalPath(path) && !MediaFiles.IsPlaylist(path) && !path.Any(char.IsControl) &&
        (MediaFiles.IsAudioFile(path) || MediaFiles.VideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));

    internal void Capture(IEnumerable<MediaItem> items, MediaItem? selected)
    {
        Queue = KeepQueue ? items.Where(i => i.IsLocal && Local(i.Source)).Take(10000).Select(i => i.Source).ToList() : [];
        LastSelection = KeepQueue && selected != null && Local(selected.Source) ? selected.Source : null;
        if (!KeepHistory) Recent.Clear();
    }
    internal bool Save(string? location = null)
    {
        string path = location ?? Location;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this));
                File.Move(temp, path, true);
                return true;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int StrCmpLogicalW(string a, string b);
    internal static string? NextVideo(string path)
    {
        if (!Local(path) || MediaFiles.IsAudioFile(path)) return null;
        string? next = null;
        try
        {
            foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(path)!))
            {
                if (!MediaFiles.VideoExtensions.Contains(Path.GetExtension(file),StringComparer.OrdinalIgnoreCase)) continue;
                if (StrCmpLogicalW(file,path)>0 && (next == null || StrCmpLogicalW(file,next)<0)) next = file;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        return next;
    }
}
