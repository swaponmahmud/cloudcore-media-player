using System.Runtime.InteropServices;
using static CloudCoreMediaPlayer.Native;

namespace CloudCoreMediaPlayer;

internal static partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_media_player_next_frame(nint player);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_scale(nint player, float factor);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_adjust_int(nint player, uint option, int value);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_adjust_float(nint player, uint option, float value);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint libvlc_media_get_codec_description(int type, uint codec);
}

internal sealed record StreamDetails(string Kind, string Codec, string Format, uint Bitrate);

public sealed partial class PlaybackEngine
{
    private static string[] VideoOptions(string[] options, int rotation) => rotation switch
    {
        90 or 180 or 270 => [.. options, "--video-filter=transform", $"--transform-type={rotation}"],
        _ => options
    };

    internal void StepFrame()
    {
        if (!HasVideo) return;
        if (State != PlaybackState.Paused) Pause(true);
        libvlc_media_player_next_frame(Player);
    }

    internal void Zoom(float factor) => libvlc_video_set_scale(Player, factor);

    internal void AdjustPicture(float brightness, float contrast, float saturation)
    {
        if (brightness == 1 && contrast == 1 && saturation == 1)
        {
            libvlc_video_set_adjust_int(Player, 0, 0);
            return;
        }
        libvlc_video_set_adjust_int(Player, 0, 1);
        libvlc_video_set_adjust_float(Player, 1, contrast);
        libvlc_video_set_adjust_float(Player, 2, brightness);
        libvlc_video_set_adjust_float(Player, 4, saturation);
    }

    internal IReadOnlyList<StreamDetails> StreamInfo()
    {
        var tracks = new List<StreamDetails>();
        nint media = libvlc_media_player_get_media(Player);
        if (media == 0) return tracks;
        try
        {
            uint count = libvlc_media_tracks_get(media, out var pointers);
            try
            {
                for (int i = 0; i < count; ++i)
                {
                    var track = Marshal.PtrToStructure<MediaTrack>(Marshal.ReadIntPtr(pointers, i * IntPtr.Size));
                    if (track.Type is < 0 or > 2) continue;
                    string kind = track.Type switch { 0 => "Audio", 1 => "Video", _ => "Subtitles" };
                    string codec = Marshal.PtrToStringUTF8(libvlc_media_get_codec_description(track.Type, track.Codec))
                        ?? "";
                    if (string.IsNullOrWhiteSpace(codec)) codec = $"0x{track.Codec:X8}";
                    string format = "";
                    if (track.Type == 1 && track.Details != 0)
                    {
                        // libvlc_video_track_t starts with height, width, pixel aspect and frame rate.
                        int h = Marshal.ReadInt32(track.Details), w = Marshal.ReadInt32(track.Details, 4);
                        int fps = Marshal.ReadInt32(track.Details, 16), div = Marshal.ReadInt32(track.Details, 20);
                        format = $"{w} × {h}";
                        if (fps > 0 && div > 0) format += $"  ·  {fps / (double)div:0.###} fps";
                    }
                    if (track.Type == 0 && track.Details != 0)
                    {
                        int channels = Marshal.ReadInt32(track.Details), hz = Marshal.ReadInt32(track.Details, 4);
                        format = $"{channels} ch  ·  {hz / 1000d:0.###} kHz";
                    }
                    tracks.Add(new(kind, codec, format, track.Bitrate));
                }
            }
            finally { if (count != 0) libvlc_media_tracks_release(pointers, count); }
        }
        finally { libvlc_media_release(media); }
        return tracks;
    }
}

internal sealed class PlaybackLoop
{
    internal long? A { get; private set; }
    internal long? B { get; private set; }
    internal void Begin(long time) { A = time; B = null; }
    internal bool End(long time)
    {
        if (A == null || time < A.Value + 250) return false;
        B = time;
        return true;
    }
    internal void Clear() => A = B = null;
    internal long? RestartAt(long time) => B is long end && time >= end ? A : null;
}
