using System.IO;
using System.Runtime.InteropServices;
using static CloudCoreMediaPlayer.Native;

namespace CloudCoreMediaPlayer;

public sealed partial class PlaybackEngine
{
    // libvlc_media_stats_t starts with i_read_bytes, f_input_bitrate and i_demux_read_bytes.
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    private struct TvStats
    {
        [FieldOffset(0)] internal uint InputBytes;
        [FieldOffset(8)] internal uint DemuxBytes;
        [FieldOffset(32)] internal uint Displayed;
        [FieldOffset(36)] internal uint Lost;
    }

    [DllImport("libvlc", CallingConvention = CallingConvention.Cdecl, EntryPoint = "libvlc_media_get_stats")]
    private static extern int ReadTvStats(nint media, out TvStats stats);

    internal uint? TvInputBytes() => TvQuality()?.Bytes;

    internal (uint Bytes, uint Displayed, uint Lost)? TvQuality()
    {
        nint media = libvlc_media_player_get_media(Player);
        if (media == 0) return null;
        try
        {
            if (ReadTvStats(media, out var stats) == 0) return null;
            return (stats.InputBytes == 0 ? stats.DemuxBytes : stats.InputBytes, stats.Displayed, stats.Lost);
        }
        finally { libvlc_media_release(media); }
    }

    internal TvCapture RecordTv(MediaItem source, string folder) => new(_instance, TvNetwork.Resolve(source), folder);

    // Record with a second input so starting and stopping a capture never restarts the picture.
    internal sealed class TvCapture : IDisposable
    {
        private nint _recorder;
        public string FileName { get; }
        public PlaybackState State => _recorder == 0 ? PlaybackState.Stopped : libvlc_media_player_get_state(_recorder);

        internal TvCapture(nint instance, MediaItem source, string folder)
        {
            var target = Path.GetFullPath(folder);
            if (!MediaFiles.IsLocalPath(target) || target.IndexOfAny(['{', '}', '\'', '"', '#', ',']) >= 0)
                throw new InvalidDataException("Choose a local folder with a simple name.");
            FileName = Path.Combine(target, $"CC-TV-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.ts");
            // Only a local, generated path goes into the output chain. The stream URL never does.
            string destination = FileName.Replace('\\', '/');
            nint media = source.IsLocal ? libvlc_media_new_path(instance, source.Source) :
                                         libvlc_media_new_location(instance, source.Source);
            if (media == 0) throw new IOException("Cannot open the recording source.");
            try
            {
                libvlc_media_add_option(media, ":no-sub-autodetect-file");
                libvlc_media_add_option(media, $":sout=#standard{{access=file,mux=ts,dst='{destination}'}}");
                _recorder = libvlc_media_player_new(instance);
                if (_recorder == 0) throw new IOException("Cannot start the recorder.");
                libvlc_media_player_set_media(_recorder, media);
                if (libvlc_media_player_play(_recorder) != 0)
                    throw new IOException("Cannot start recording.");
            }
            catch
            {
                Dispose();
                throw;
            }
            finally { libvlc_media_release(media); }
        }

        public void Dispose()
        {
            if (_recorder == 0) return;
            libvlc_media_player_stop(_recorder);
            libvlc_media_player_release(_recorder);
            _recorder = 0;
        }
    }
}
