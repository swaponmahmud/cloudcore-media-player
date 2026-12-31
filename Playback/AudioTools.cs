using System.IO;
using System.Runtime.InteropServices;
using static CloudCoreMediaPlayer.Native;

namespace CloudCoreMediaPlayer;

internal static partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "libvlc_retain")]
    internal static extern void RetainAudioInstance(nint instance);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "libvlc_free")]
    internal static extern void FreeAudioTag(nint value);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "libvlc_media_get_meta")]
    internal static extern nint ReadAudioTag(nint media, int field);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "libvlc_media_parse_with_options")]
    internal static extern int ParseAudioTags(nint media, int options, int timeoutMs);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "libvlc_media_get_parsed_status")]
    internal static extern int AudioTagStatus(nint media);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_audio_set_callbacks(nint player, AudioSamples play, nint pause, nint resume,
        nint flush, nint drain, nint opaque);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void AudioSamples(nint opaque, nint samples, uint count, long pts);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_audio_set_format(nint player, [MarshalAs(UnmanagedType.LPStr)] string format,
        uint rate, uint channels);
}

public sealed partial class PlaybackEngine
{
    // Share the plugin cache, but retain the native instance until each player has stopped.
    private PlaybackEngine(PlaybackEngine source, nint window)
    {
        ObjectDisposedException.ThrowIf(source._instance == 0, source);
        _instance = source._instance;
        RetainAudioInstance(_instance);
        _player = libvlc_media_player_new(_instance);
        if (_player == 0)
        {
            Dispose();
            throw new InvalidOperationException("Could not create an audio player.");
        }
        libvlc_media_player_set_hwnd(Player, window);
        libvlc_video_set_mouse_input(Player, 0);
        libvlc_video_set_key_input(Player, 0);
    }

    internal PlaybackEngine? OpenMusic(MediaItem item, nint window, AudioSamples? samples = null)
    {
        if (!item.IsLocal || !item.IsAudio || (samples == null && !item.IsMusicOnly)) return null;
        var secondary = new PlaybackEngine(this, window);
        var media = libvlc_media_new_path(_instance, item.Source);
        if (media != 0)
        {
            try
            {
                libvlc_media_add_option(media, ":no-video");
                libvlc_media_add_option(media, ":no-sub-autodetect-file");
                if (samples == null)
                {
                    libvlc_media_add_option(media, ":start-paused");
                    if (_profile != null && !secondary.EnableSound(_profile))
                    {
                        secondary.Dispose();
                        return null;
                    }
                    secondary.Volume(0, true);
                }
                else
                {
                    // The PCM callback replaces device output for this analysis player only.
                    libvlc_audio_set_callbacks(secondary.Player, samples, 0, 0, 0, 0, 0);
                    libvlc_audio_set_format(secondary.Player, "S16N", MusicSpectrum.Rate, 1);
                }
                libvlc_media_player_set_media(secondary.Player, media);
                if (libvlc_media_player_play(secondary.Player) == 0) return secondary;
            }
            finally { libvlc_media_release(media); }
        }
        secondary.Dispose();
        return null;
    }

    internal MusicTags OpenMusicTags() => new(_instance);
}

internal sealed record Song(string Path, string Title, string Artist, string Album, string Genre, int Number);

internal sealed class MusicTags : IDisposable
{
    private readonly nint _instance;
    internal MusicTags(nint instance)
    {
        if (instance == 0) throw new ObjectDisposedException(nameof(PlaybackEngine));
        _instance = instance;
        RetainAudioInstance(instance);
    }

    internal Song Read(string path, CancellationToken token)
    {
        string title = Path.GetFileNameWithoutExtension(path);
        string album = Path.GetFileName(Path.GetDirectoryName(path)) ?? "";
        if (album.Length == 0) album = "Unknown album";
        var media = libvlc_media_new_path(_instance, path);
        if (media == 0) return new(path, title, "Unknown artist", album, "Unknown genre", 0);
        try
        {
            // libvlc_media_parse_local = 0. Avoid artwork and Internet metadata requests.
            if (ParseAudioTags(media, 0, 1800) == 0)
            {
                long deadline = Environment.TickCount64 + 2000;
                while (AudioTagStatus(media) == 0 && Environment.TickCount64 < deadline)
                {
                    token.ThrowIfCancellationRequested();
                    Thread.Sleep(8);
                }
            }
            string Tag(int field, string fallback)
            {
                nint value = ReadAudioTag(media, field);
                if (value == 0) return fallback;
                try
                {
                    string text = Marshal.PtrToStringUTF8(value)?.Trim() ?? "";
                    if (text.Length == 0) return fallback;
                    return text.Length > 256 ? text[..256] : text;
                }
                finally { FreeAudioTag(value); }
            }
            int.TryParse(Tag(5, "0").Split('/')[0], out int number);
            return new(path, Tag(0, title), Tag(1, Tag(23, "Unknown artist")), Tag(4, album), Tag(2, "Unknown genre"), number);
        }
        finally { libvlc_media_release(media); }
    }

    public void Dispose() => libvlc_release(_instance);
}

// Analyze only the chosen file. No microphone or system playback capture is involved.
internal sealed class MusicSpectrum : IDisposable
{
    internal const int Rate = 24000;
    private readonly short[] _pcm = new short[1024];
    private readonly AudioSamples _callback;
    private readonly MediaItem _item;
    private readonly nint _window;
    private PlaybackEngine? _probe;
    private long _lastSync, _lastAudioAt;
    private float _speed = 1;
    private readonly double[] _levels = new double[22];
    private int _frames;
    internal int Frames => Volatile.Read(ref _frames);

    internal MusicSpectrum(PlaybackEngine main, MediaItem item, nint window)
    {
        _item = item;
        _window = window;
        _callback = Receive;
        _probe = main.OpenMusic(item, window, _callback);
    }

    private void Receive(nint _, nint samples, uint count, long pts)
    {
        if (samples == 0 || count == 0 || count > int.MaxValue / 2) return;
        int n = Math.Min(_pcm.Length, (int)count);
        lock (_pcm)
        {
            Array.Copy(_pcm, n, _pcm, 0, _pcm.Length - n);
            Marshal.Copy(samples + 2 * ((int)count - n), _pcm, _pcm.Length - n, n);
            _lastAudioAt = Environment.TickCount64;
            Interlocked.Increment(ref _frames);
        }
    }

    internal void Sync(PlaybackEngine main, float speed)
    {
        if (_probe == null) return;
        if (main.State == PlaybackState.Paused)
        {
            if (_probe.State == PlaybackState.Playing) _probe.Pause(true);
            return;
        }
        if (main.State != PlaybackState.Playing) return;
        if (_probe.State == PlaybackState.Paused) _probe.Pause(false);
        if (Environment.TickCount64 < _lastSync) return;
        if (_probe.State == PlaybackState.Ended && main.Length - main.Time > 1500)
        {
            _probe.Dispose();
            try { _probe = main.OpenMusic(_item, _window, _callback); _speed = 1; }
            catch (InvalidOperationException) { _probe = null; }
            return;
        }
        if (_speed != speed && _probe.Rate(speed)) _speed = speed;
        if (_probe.Seekable && Math.Abs(_probe.Time - main.Time) > 500) _probe.Seek(main.Time);
        _lastSync = Environment.TickCount64 + 800;
    }

    internal double[] Levels(bool playing)
    {
        Span<short> snapshot = stackalloc short[_pcm.Length];
        lock (_pcm)
        {
            _pcm.CopyTo(snapshot);
            playing &= Environment.TickCount64 - _lastAudioAt < 350;
        }
        Measure(snapshot, _levels, playing);
        return _levels;
    }

    // Hann-windowed Goertzel bins centered at logarithmically spaced frequencies.
    internal static void Measure(ReadOnlySpan<short> pcm, Span<double> levels, bool playing)
    {
        Span<double> signal = stackalloc double[pcm.Length];
        if (playing)
            for (int i = 0; i < pcm.Length; i++)
                signal[i] = pcm[i] / 32768d * (.5 - .5 * Math.Cos(2 * Math.PI * i / pcm.Length));
        for (int b = 0; b < levels.Length; b++)
        {
            double peak = 0;
            if (playing)
            {
                double hz = 55 * Math.Pow(2, b / 3d);
                double c = 2 * Math.Cos(2 * Math.PI * hz / Rate), x = 0, y = 0;
                foreach (double a in signal) (x, y) = (a + c * x - y, x);
                double magnitude = Math.Sqrt(Math.Max(0, x * x + y * y - c * x * y)) * 4 / pcm.Length;
                peak = Math.Clamp(1 + 20 * Math.Log10(magnitude + 1e-6) / 54, 0, 1);
            }
            levels[b] = Math.Max(peak, levels[b] * .82);
        }
    }

    public void Dispose()
    {
        _probe?.Dispose();
        GC.KeepAlive(_callback);
    }
}
