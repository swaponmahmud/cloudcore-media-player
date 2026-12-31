using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static CloudCoreMediaPlayer.Native;

namespace CloudCoreMediaPlayer;

internal static partial class Native
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate nint LockVideo(nint context, nint planes);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void DisplayVideo(nint context, nint picture);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_callbacks(nint player, LockVideo acquire, nint unlock,
        DisplayVideo display, nint context);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_format(nint player, [MarshalAs(UnmanagedType.LPStr)] string chroma,
        uint width, uint height, uint pitch);
}

// This decoder never shares the playing video's HWND, audio device or timeline.
internal sealed class VideoPreview : IAsyncDisposable
{
    private const int Width = 192, Height = 108, Pitch = Width * 4;
    private readonly SemaphoreSlim _gate = new(1);
    private nint _instance;
    private bool _disposed;

    internal static bool Supports(MediaItem item) =>
        item.IsLocal && MediaFiles.VideoExtensions.Contains(Path.GetExtension(item.Source), StringComparer.OrdinalIgnoreCase);

    internal async Task<BitmapSource?> RenderAsync(MediaItem item, long position, CancellationToken token)
    {
        if (!Supports(item)) return null;
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_disposed) return null;
            return await Task.Run(() => Decode(item.Source, position, token), token).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private static nint CreateDecoder()
    {
        string[] options = ["--no-audio", "--no-spu", "--no-osd", "--no-sub-autodetect-file",
            "--no-video-title-show", "--avcodec-hw=none", "--no-plugins-cache", "--quiet"];
        nint[] args = Array.ConvertAll(options, Marshal.StringToCoTaskMemUTF8);
        var pin = GCHandle.Alloc(args, GCHandleType.Pinned);
        try { return libvlc_new(args.Length, pin.AddrOfPinnedObject()); }
        finally
        {
            pin.Free();
            foreach (var arg in args) Marshal.FreeCoTaskMem(arg);
        }
    }

    private BitmapSource? Decode(string path, long position, CancellationToken token)
    {
        // Mapped shares look like local paths. Do not make additional network requests on hover.
        if (new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram)) return null;
        token.ThrowIfCancellationRequested();
        if (_instance == 0) _instance = CreateDecoder();
        if (_instance == 0) return null;
        var player = libvlc_media_player_new(_instance);
        if (player == 0) return null;
        using var received = new ManualResetEventSlim(false);
        var bytes = new byte[Pitch * Height];
        // The memory video output requires a 32-byte aligned plane.
        var allocation = Marshal.AllocHGlobal(Pitch * 128 + 31);
        nint aligned = (allocation + 31) & ~(nint)31;
        LockVideo acquire = (_, planes) => { Marshal.WriteIntPtr(planes, aligned); return 0; };
        DisplayVideo display = (_, _) =>
        {
            if (received.IsSet) return;
            Marshal.Copy(aligned, bytes, 0, bytes.Length);
            received.Set();
        };
        try
        {
            libvlc_video_set_callbacks(player, acquire, 0, display, 0);
            libvlc_video_set_format(player, "RV32", Width, Height, Pitch);
            var media = libvlc_media_new_path(_instance, path);
            if (media == 0) return null;
            try
            {
                libvlc_media_add_option(media, ":start-time=" + (position / 1000d).ToString("F3", CultureInfo.InvariantCulture));
                libvlc_media_player_set_media(player, media);
            }
            finally { libvlc_media_release(media); }
            if (libvlc_media_player_play(player) != 0 || !received.Wait(3000, token)) return null;
            var result = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, bytes, Pitch);
            result.Freeze();
            return result;
        }
        finally
        {
            libvlc_media_player_stop(player);
            libvlc_media_player_release(player);
            GC.KeepAlive(acquire);
            GC.KeepAlive(display);
            Marshal.FreeHGlobal(allocation);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            if (_instance != 0) libvlc_release(_instance);
            _instance = 0;
        }
        finally { _gate.Release(); }
    }
}
