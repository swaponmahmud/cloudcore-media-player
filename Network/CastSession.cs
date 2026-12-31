using System.IO;
using System.Net;
using static CloudCoreMediaPlayer.Native;

namespace CloudCoreMediaPlayer;

public sealed partial class PlaybackEngine
{
    internal CastSession Cast(string path, IPAddress receiver, LanAddress local) => new(_instance, path, receiver, local);

    internal sealed class CastSession : IDisposable
    {
        private nint _output;
        internal PlaybackState State => _output == 0 ? PlaybackState.Stopped : libvlc_media_player_get_state(_output);

        internal CastSession(nint instance, string path, IPAddress receiver, LanAddress local)
        {
            if (!local.Contains(receiver) || receiver.Equals(local.Address) || !MediaFiles.IsLocalPath(path) || !LibrarySource.Playable(Path.GetFileName(path)))
                throw new InvalidDataException("Choose a local media file and a receiver on your private subnet.");
            nint media = libvlc_media_new_path(instance, path);
            if (media == 0) throw new IOException();
            try
            {
                // Only a parsed private IPv4 literal can be interpolated into the VLC output chain.
                libvlc_media_add_option(media, ":no-sub-autodetect-file");
                libvlc_media_add_option(media, ":demux-filter=demux_chromecast");
                libvlc_media_add_option(media, $":sout=#chromecast{{ip={receiver}}}");
                _output = libvlc_media_player_new(instance);
                if (_output == 0) throw new IOException();
                libvlc_media_player_set_media(_output, media);
                if (libvlc_media_player_play(_output) != 0) throw new IOException();
            }
            catch { Dispose(); throw; }
            finally { libvlc_media_release(media); }
        }

        public void Dispose()
        {
            if (_output == 0) return;
            libvlc_media_player_stop(_output);
            libvlc_media_player_release(_output);
            _output = 0;
        }
    }
}
