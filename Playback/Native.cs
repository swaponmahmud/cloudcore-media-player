using System.Runtime.InteropServices;
using System.IO;

namespace CloudCoreMediaPlayer;

// The libvlc 3 public C ABI. Times are milliseconds, track offsets are microseconds.
public enum PlaybackState { Idle, Opening, Buffering, Playing, Paused, Stopped, Ended, Error }

internal static partial class Native
{
    const string Dll = "libvlc";
    private static readonly Lazy<nint> Library = new(() =>
        NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64", "libvlc.dll"),
            typeof(Native).Assembly, DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32));

    internal static void Initialize() => NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,
        (name, _, _) => name == Dll ? Library.Value : 0);

    [StructLayout(LayoutKind.Sequential)]
    internal struct TrackDescription { public int Id; public nint Name, Next; }

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_new(int count, nint args);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_release(nint instance);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_get_version();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_media_player_new(nint instance);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_player_release(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_player_set_hwnd(nint player, nint hwnd);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_mouse_input(nint player, uint enabled);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_key_input(nint player, uint enabled);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_media_new_location(nint instance, [MarshalAs(UnmanagedType.LPUTF8Str)] string url);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_media_new_path(nint instance, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_add_option(nint media, [MarshalAs(UnmanagedType.LPUTF8Str)] string option);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_player_set_media(nint player, nint media);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_release(nint media);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_media_player_play(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_player_stop(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_player_set_pause(nint player, int pause);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern PlaybackState libvlc_media_player_get_state(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint libvlc_media_player_has_vout(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern long libvlc_media_player_get_length(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern long libvlc_media_player_get_time(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_player_set_time(nint player, long time);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_media_player_is_seekable(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_media_player_set_rate(nint player, float rate);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_audio_set_volume(nint player, int volume);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_audio_set_mute(nint player, int mute);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_audio_get_track(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_audio_set_track(nint player, int id);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_audio_get_track_description(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_video_get_spu_description(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_video_get_spu(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_video_set_spu(nint player, int id);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_track_description_list_release(nint list);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_audio_set_delay(nint player, long us);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_video_set_spu_delay(nint player, long us);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_media_player_add_slave(nint player, int type, [MarshalAs(UnmanagedType.LPUTF8Str)] string uri, byte select);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_video_take_snapshot(nint player, uint output, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint width, uint height);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_aspect_ratio(nint player, [MarshalAs(UnmanagedType.LPUTF8Str)] string? ratio);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_video_get_size(nint player, uint output, out uint width, out uint height);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_audio_equalizer_new();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_audio_equalizer_set_preamp(nint eq, float value);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_media_player_get_media(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint libvlc_media_tracks_get(nint media, out nint tracks);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_tracks_release(nint tracks, uint count);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MediaTrack
    {
        public uint Codec, Original;
        public int Id, Type, Profile, Level;
        public nint Details;
        public uint Bitrate;
    }
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_audio_equalizer_set_amp_at_index(nint eq, float value, uint band);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int libvlc_media_player_set_equalizer(nint player, nint eq);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_audio_equalizer_release(nint eq);
}
