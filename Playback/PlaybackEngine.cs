using System.Runtime.InteropServices;
using static CloudCoreMediaPlayer.Native;

namespace CloudCoreMediaPlayer;

public sealed partial class PlaybackEngine : IDisposable
{
    private nint _instance, _player;
    private nint Player => _player != 0 ? _player : throw new ObjectDisposedException(nameof(PlaybackEngine));

    static PlaybackEngine() => Initialize();
    public PlaybackEngine(nint window, bool silentTest = false, int rotation = 0, string[]? extraOptions = null)
    {
        if (window == 0) throw new ArgumentException("A video window is required.");
        string[] options = silentTest ? ["--quiet", "--no-video-title-show", "--aout=dummy", "--no-osd", "--no-plugins-cache"]
                                      : ["--quiet", "--no-video-title-show", "--no-osd", "--no-plugins-cache"];
        options = VideoOptions(options, rotation);
        if (extraOptions is { Length: > 0 }) options = [..options, ..extraOptions];
        nint[] args = Array.ConvertAll(options, Marshal.StringToCoTaskMemUTF8);
        var pin = GCHandle.Alloc(args, GCHandleType.Pinned);
        try { _instance = libvlc_new(args.Length, pin.AddrOfPinnedObject()); }
        finally
        {
            pin.Free();
            foreach (var ptr in args) Marshal.FreeCoTaskMem(ptr);
        }
        if (_instance == 0) throw new InvalidOperationException("Could not load the playback engine.");
        _player = libvlc_media_player_new(_instance);
        if (_player == 0)
        {
            Dispose();
            throw new InvalidOperationException("Could not create the media player.");
        }
        libvlc_media_player_set_hwnd(Player, window);
        libvlc_video_set_mouse_input(Player, 0);
        libvlc_video_set_key_input(Player, 0);
    }

    public string Version => Marshal.PtrToStringUTF8(libvlc_get_version()) ?? "3";
    public PlaybackState State => libvlc_media_player_get_state(Player);
    public long Length => Math.Max(0, libvlc_media_player_get_length(Player));
    public long Time => Math.Max(0, libvlc_media_player_get_time(Player));
    public bool Seekable => Length > 0 && libvlc_media_player_is_seekable(Player) != 0;
    public bool HasVideo => libvlc_media_player_has_vout(Player) != 0;
    public string Resolution => libvlc_video_get_size(Player, 0, out var w, out var h) == 0 ? $"{w} × {h}" : "";

    internal string Decoder { get; set; } = "any";
    internal string[] TrackOptions { get; set; } = [];
    public bool Play(MediaItem item, bool hardware = true, int bufferMs = 1000)
    {
        item = TvNetwork.Resolve(item);
        Stop();
        nint media = item.IsLocal ? libvlc_media_new_path(_instance, item.Source)
                                 : libvlc_media_new_location(_instance, item.Source);
        if (media == 0) return false;
        try
        {
            libvlc_media_add_option(media, ":avcodec-hw=" + (hardware ? PlayerData.ValidDecoder(Decoder) : "none"));
            foreach (var option in TrackOptions)
                if (option.StartsWith("--audio-language=") || option.StartsWith("--sub-language="))
                    libvlc_media_add_option(media, ":" + option[2..]);
            // A same-stem film subtitle can otherwise outlive and stall a shorter music file.
            if (item.IsAudio) libvlc_media_add_option(media, ":no-sub-autodetect-file");
            if (item.IsMusicOnly) libvlc_media_add_option(media, ":no-video");
            if (!item.IsLocal) libvlc_media_add_option(media, $":network-caching={Math.Clamp(bufferMs, 100, 10000)}");
            libvlc_media_player_set_media(Player, media);
        }
        finally { libvlc_media_release(media); }
        return libvlc_media_player_play(Player) == 0;
    }
    public void Stop()
    {
        if (_output != null) _output.Aborting = true;
        libvlc_media_player_stop(Player);
        if (_output != null) { _output.Reset(); _output.Aborting = false; }
    }
    public void Pause(bool pause) => libvlc_media_player_set_pause(Player, pause ? 1 : 0);
    public void Seek(long milliseconds)
    {
        if (Seekable) libvlc_media_player_set_time(Player, Math.Clamp(milliseconds, 0, Length));
    }
    public bool Rate(float rate) => libvlc_media_player_set_rate(Player, rate) == 0;
    public void Volume(int volume, bool mute)
    {
        if (_output != null) { _output.Level = mute ? 0 : Math.Clamp(volume,0,200); return; }
        libvlc_audio_set_volume(Player, Math.Clamp(volume, 0, 200));
        libvlc_audio_set_mute(Player, mute ? 1 : 0);
    }

    public IReadOnlyList<(int Id, string Name, bool Selected)> Tracks(bool audio)
    {
        var tracks = new List<(int, string, bool)>();
        int current = audio ? libvlc_audio_get_track(Player) : libvlc_video_get_spu(Player);
        var head = audio ? libvlc_audio_get_track_description(Player) : libvlc_video_get_spu_description(Player);
        if (head == 0) return tracks;
        try
        {
            for (var ptr = head; ptr != 0;)
            {
                var t = Marshal.PtrToStructure<TrackDescription>(ptr);
                tracks.Add((t.Id, Marshal.PtrToStringUTF8(t.Name) ?? $"Track {t.Id}", t.Id == current));
                ptr = t.Next;
            }
        }
        finally { libvlc_track_description_list_release(head); }
        return tracks;
    }
    public bool SelectTrack(bool audio, int id) =>
        (audio ? libvlc_audio_set_track(Player, id) : libvlc_video_set_spu(Player, id)) == 0;
    public bool AddTrack(string path, bool audio) =>
        libvlc_media_player_add_slave(Player, audio ? 1 : 0, new Uri(path).AbsoluteUri, 1) == 0;
    public bool Delay(bool audio, int ms) =>
        (audio ? libvlc_audio_set_delay(Player, ms * 1000L) : libvlc_video_set_spu_delay(Player, ms * 1000L)) == 0;
    public bool Snapshot(string path) => HasVideo && libvlc_video_take_snapshot(Player, 0, path, 0, 0) == 0;
    public void Aspect(string? ratio) => libvlc_video_set_aspect_ratio(Player, ratio);
    public (string Rate, string Bitrate) AudioInfo()
    {
        var media = libvlc_media_player_get_media(Player);
        if (media == 0) return ("-- kHz", "-- Kbps");
        try
        {
            uint count = libvlc_media_tracks_get(media, out var entries);
            try
            {
                int selected = libvlc_audio_get_track(Player);
                for (int i = 0; i < count; i++)
                {
                    var track = Marshal.PtrToStructure<MediaTrack>(Marshal.ReadIntPtr(entries, i * IntPtr.Size));
                    if (track.Type != 0 || track.Details == 0 || selected >= 0 && track.Id != selected) continue;
                    int hz = Marshal.ReadInt32(track.Details, 4);
                    return (hz > 0 ? $"{hz / 1000d:0.###} kHz" : "-- kHz",
                            track.Bitrate > 0 ? $"{Math.Round(track.Bitrate / 1000d)} Kbps" : "-- Kbps");
                }
            }
            finally { if (count != 0) libvlc_media_tracks_release(entries, count); }
        }
        finally { libvlc_media_release(media); }
        return ("-- kHz", "-- Kbps");
    }

    public bool Equalize(float[]? bands, float preamp = 0)
    {
        if (bands == null) return libvlc_media_player_set_equalizer(Player, 0) == 0;
        if (bands.Length != 10) throw new ArgumentException("Ten frequency bands required.");
        nint eq = libvlc_audio_equalizer_new();
        if (eq == 0) return false;
        try
        {
            if (libvlc_audio_equalizer_set_preamp(eq, preamp) != 0) return false;
            for (uint i = 0; i < bands.Length; ++i)
                if (libvlc_audio_equalizer_set_amp_at_index(eq, bands[i], i) != 0) return false;
            return libvlc_media_player_set_equalizer(Player, eq) == 0;
        }
        finally { libvlc_audio_equalizer_release(eq); }
    }
    public void Dispose()
    {
        if (_player != 0)
        {
            Stop();
            libvlc_media_player_release(_player);
            _player = 0;
            _output?.Dispose();
            _output = null;
        }
        if (_instance != 0) { libvlc_release(_instance); _instance = 0; }
    }
}
