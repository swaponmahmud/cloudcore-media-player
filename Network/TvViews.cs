using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using static CloudCoreMediaPlayer.NetworkPanel;

namespace CloudCoreMediaPlayer;

internal sealed class TvMosaic : Window
{
    private readonly List<(TvChannel Channel, VideoSurface Surface, Button Button, PlaybackEngine? Player)> _tiles = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(225) };
    private int _opened;
    private readonly HashSet<PlaybackEngine> _ready = [];
    internal TvChannel? Selected { get; private set; }

    internal TvMosaic(Window owner, TvChannel[] channels, int count)
    {
        Owner = owner;
        Title = "CC Player   ·   Multiview";
        Style = (Style)FindResource("BaseWindow");
        WindowState = WindowState.Maximized;
        var root = new DockPanel { Margin = new Thickness(8) };
        var control = new WrapPanel();
        DockPanel.SetDock(control, Dock.Top);
        root.Children.Add(control);
        var info = new TextBlock { Text = "Select a channel below to hear its audio.", Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap };
        Command(control, "Watch selected", () => DialogResult = true, true);
        Command(control, "Close", Close);
        control.Children.Add(info);
        int side = (int)Math.Sqrt(count);
        var grid = new UniformGrid { Rows = side, Columns = side };
        root.Children.Add(grid);
        Content = root;
        Selected = channels[0];
        foreach (var channel in channels)
        {
            var panel = new DockPanel { Margin = new Thickness(3) };
            var select = new Button { Content = channel.Name, ToolTip = channel.Name, Height = 32 };
            select.Click += (_, _) =>
            {
                Selected = channel;
                info.Text = "Audio · " + channel.Name;
                foreach (var tile in _tiles) tile.Player?.Volume(80, tile.Channel != channel);
            };
            DockPanel.SetDock(select, Dock.Bottom);
            panel.Children.Add(select);
            var screen = new VideoSurface();
            panel.Children.Add(screen);
            grid.Children.Add(panel);
            _tiles.Add((channel, screen, select, null));
        }
        Loaded += (_, _) => _clock.Start();
        _clock.Tick += (_, _) =>
        {
            if (_opened < _tiles.Count)
            {
                var tile = _tiles[_opened];
                try
                {
                    tile.Player = new PlaybackEngine(tile.Surface.Handle);
                    tile.Player.Volume(80, tile.Channel != Selected);
                    tile.Player.Play(new MediaItem(tile.Channel.Address, tile.Channel.Name));
                }
                catch (InvalidOperationException) { tile.Button.Content = "Unavailable · " + tile.Channel.Name; }
                _tiles[_opened++] = tile;
                if (_opened == _tiles.Count) _clock.Interval = TimeSpan.FromSeconds(1);
            }
            foreach (var tile in _tiles)
            {
                if (tile.Player == null) continue;
                if (tile.Player.State == PlaybackState.Playing && _ready.Add(tile.Player))
                    tile.Player.Volume(80, tile.Channel != Selected);
                string prefix = tile.Player.State is PlaybackState.Error or PlaybackState.Ended ? "Offline · " :
                    tile.Channel == Selected ? "▶  " : "";
                tile.Button.Content = prefix + tile.Channel.Name;
            }
        };
        Closing += (_, _) =>
        {
            _clock.Stop();
            foreach (var tile in _tiles) tile.Player?.Dispose();
        };
    }
}

internal sealed class TvReplay : Window
{
    private readonly PlaybackEngine.TvCapture _capture;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly VideoSurface _screen = new();
    private readonly TextBlock _status = new() { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
    private readonly long _start = Environment.TickCount64;
    private PlaybackEngine? _player;
    private long _pending = -1, _last, _duration;
    private bool _complete, _paused;

    internal TvReplay(Window owner, PlaybackEngine.TvCapture capture)
    {
        _capture = capture;
        Title = "CC Player   ·   Live TV replay";
        Owner = owner;
        Style = (Style)FindResource("BaseWindow");
        Width = 900;
        Height = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(12) };
        var controls = new WrapPanel();
        Command(controls, "−30 s", () => Replay(Math.Max(0, _last - 30000)));
        Command(controls, "−10 s", () => Replay(Math.Max(0, _last - 10000)));
        var pause = Command(controls, "Pause", primary: true);
        pause.Click += (_, _) =>
        {
            _paused = !_paused;
            pause.Content = _paused ? "Resume" : "Pause";
            _player?.Pause(_paused);
        };
        Command(controls, "+10 s", () => Replay(Math.Min(_last + 10000, Math.Max(0, _duration - 4000))));
        Command(controls, "Near live", () => Replay(Math.Max(0, _duration - 4000)));
        Command(controls, "Back to live TV", Close);
        DockPanel.SetDock(controls, Dock.Bottom);
        root.Children.Add(controls);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(_status);
        root.Children.Add(_screen);
        Content = root;
        Loaded += (_, _) => { Update(); _timer.Start(); };
        _timer.Tick += (_, _) => Update();
        Closing += (_, _) =>
        {
            _timer.Stop();
            _player?.Dispose();
            _capture.Dispose();
            try { File.Delete(_capture.FileName); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(this, "Could not remove the temporary replay. Delete " + _capture.FileName + " after closing CC Player."); }
        };
    }

    private void Replay(long time)
    {
        if (_player == null) return;
        _pending = _last = time;
        if (_player.State is PlaybackState.Playing or PlaybackState.Paused && _player.Seekable && time < _player.Length)
        {
            _player.Seek(time);
            _pending = -1;
        }
        else _player.Play(new MediaItem(_capture.FileName, "Replay"));
    }

    private void Update()
    {
        try
        {
            var file = new FileInfo(_capture.FileName);
            long size = file.Exists ? file.Length : 0;
            if (!_complete)
            {
                _duration = Environment.TickCount64 - _start;
                if (size >= 2_000_000_000 || _duration >= 3600000 || _capture.State is PlaybackState.Error or PlaybackState.Ended or PlaybackState.Stopped ||
                    _duration >= 30000 && size == 0)
                {
                    _complete = true;
                    _capture.Dispose();
                }
            }
            if (size == 0 || _duration < 5000 && !_complete)
            { _status.Text = _complete ? "No data was recorded. Check your provider's recording support." : "Buffering the first few seconds…"; return; }
            if (_player == null) { _player = new PlaybackEngine(_screen.Handle); Replay(0); }
            if (_player.State == PlaybackState.Playing)
            {
                if (_pending > 0 && _player.Seekable) { _player.Seek(_pending); _pending = -1; }
                else if (_pending <= 0) { _last = _player.Time; _pending = -1; }
                if (_paused) _player.Pause(true);
            }
            if (!_complete && !_paused && _player.State == PlaybackState.Ended && _duration > _last + 5000) Replay(_last);
            _status.Text = _player.State == PlaybackState.Error ? "This stream cannot be replayed. Try a different channel." :
                $@"{(_paused ? "Paused" : _player.State)}  ·  {TimeSpan.FromMilliseconds(_last):hh\:mm\:ss} / ~{TimeSpan.FromMilliseconds(_duration):hh\:mm\:ss}  ·  {size / 1_000_000.0:0.0} MB  ·  {(_complete ? "Buffer stopped" : "Recording")}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _timer.Stop();
            _capture.Dispose();
            _status.Text = "Could not read the replay buffer. Check disk space and stream support.";
        }
    }
}
