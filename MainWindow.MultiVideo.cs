using System.Windows;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private MultiVideoWindow? _fourVideos;

    private void ShowFourVideos()
    {
        if (_fourVideos is { } existing)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }
        var window = new MultiVideoWindow(_testing, _hardware, _prefs.Decoder, (int)Volume.Value, _mute)
        {
            Owner = this
        };
        _fourVideos = window;
        window.Closed += (_, _) => _fourVideos = null;
        window.Show();
        if (_engine is not { State: PlaybackState.Playing or PlaybackState.Paused } player) return;
        bool paused = player.State == PlaybackState.Paused;
        long position = player.Time;
        if (!paused) player.Pause(true);
        if (Current is { IsLocal: true } current && MultiVideoWindow.IsVideo(current.Source))
            window.OpenVideos([current.Source], 0, position, paused);
    }

    private void MultiVideoClosing()
    {
        _fourVideos?.Close();
        _fourVideos = null;
    }
}
