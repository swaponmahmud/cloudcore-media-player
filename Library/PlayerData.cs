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
    public bool PrivateMode { get; set; }
    public bool Normalize { get; set; }
    public string ListeningMode { get; set; } = "";
    public bool LowMemory { get; set; }
    public bool AutoDownload { get; set; }
    public bool CrashRecovery { get; set; } = true;
    public string Decoder { get; set; } = "any";
    public Dictionary<string,EpisodeRule> Rules { get; set; } = [];
    public Dictionary<string,Listening> Plays { get; set; } = [];
    public List<string> Screenshots { get; set; } = [];
    public bool SingleClickPause { get; set; } = true;
    public bool DragPicture { get; set; } = true;
    public bool UhdPriority { get; set; } = true;
    public bool OnlineCovers { get; set; }
    public bool EdgeSeek { get; set; }
    public bool QueueFolder { get; set; }
    public int WheelStep { get; set; } = 5;
    public SoundProfile ProSound { get; set; } = new();
    public bool OnlineLyrics { get; set; }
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
            p.Decoder = ValidDecoder(p.Decoder);
            if(p.ListeningMode is not ("spatializer" or "karaoke" or "stereowiden")) p.ListeningMode="";
            p.Rules = (p.Rules ?? []).Where(k=>k.Value is { Intro: >=0 and <=3600, Outro: >=0 and <=3600 })
                .Take(500).ToDictionary();
            p.Plays = (p.Plays ?? []).Where(k=>Local(k.Key) && k.Value is { Count: >=0 })
                .Take(5000).ToDictionary();
            p.Screenshots = (p.Screenshots ?? []).Where(s=>!string.IsNullOrEmpty(s) && MediaFiles.IsLocalPath(s)
                && s.EndsWith(".png",StringComparison.OrdinalIgnoreCase)).Take(200).ToList();
            p.WheelStep = Math.Clamp(p.WheelStep, 1, 25);
            (p.ProSound ??= new()).Validate();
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

    internal static string ValidDecoder(string? name) => name is "none" or "dxva2" or "d3d11va" ? name : "any";
    internal void Capture(IEnumerable<MediaItem> items, MediaItem? selected)
    {
        if (PrivateMode) return;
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
    internal static List<string> FolderVideos(string path)
    {
        if (!Local(path) || MediaFiles.IsAudioFile(path)) return [];
        try
        {
            var files = Directory.EnumerateFiles(Path.GetDirectoryName(path)!)
                .Where(f => MediaFiles.VideoExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .Take(10000).ToList();
            files.Sort(StrCmpLogicalW);
            return files;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }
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
