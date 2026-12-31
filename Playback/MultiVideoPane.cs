using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

internal sealed class MultiVideoPane : Border, IDisposable
{
    private readonly VideoSurface _screen = new() { Visibility = Visibility.Hidden };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, SmallChange = 1000, LargeChange = 5000, IsEnabled = false };
    private readonly Button _sound, _play, _choose, _clear;
    private readonly TextBlock _title, _time, _info;
    private readonly bool _testing, _hardware;
    private readonly string _decoder;
    private readonly int _index;
    private string? _path;
    private int _volume;
    private bool _paused, _opening, _updating, _dragging, _disposed, _displayed;
    private long _resume, _started;
    private PlaybackState _previous;
    internal PlaybackEngine? Engine { get; private set; }
    internal bool Occupied => _path != null;
    internal bool Audible { get; private set; }
    internal bool Failed { get; private set; }

    private static Brush ColorOf(string key) => (Brush)Application.Current.FindResource(key);
    private static TextBlock Label(string text, double size = 13) => new()
    {
        Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center, Foreground = ColorOf("Ink")
    };
    private static Button ControlButton(string text, string description, Action action)
    {
        var button = new Button
        {
            Content = text, ToolTip = description, FontSize = 13, Height = 29, Padding = new Thickness(8, 0, 8, 0),
            Background = ColorOf("Line")
        };
        AutomationProperties.SetName(button, description);
        button.Click += (_, _) => action();
        return button;
    }

    internal MultiVideoPane(int index, bool testing, bool hardware, string decoder,
        Action choose, Action selectAudio, Action clear)
    {
        _index = index;
        _testing = testing;
        _hardware = hardware;
        _decoder = decoder;
        string number = (index + 1).ToString();
        AutomationProperties.SetName(this, "Video " + number);
        AutomationProperties.SetName(_seek, "Seek video " + number);
        Margin = new Thickness(5);
        BorderThickness = new Thickness(1.5);
        CornerRadius = new CornerRadius(10);
        BorderBrush = ColorOf("Line");
        Background = new SolidColorBrush(Color.FromRgb(19, 32, 49));
        var layout = new DockPanel();
        Child = layout;

        var header = new DockPanel { Margin = new Thickness(10, 6, 8, 6) };
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        var badge = Label("0" + number);
        badge.Foreground = ColorOf("Accent");
        badge.FontWeight = FontWeights.SemiBold;
        badge.Margin = new Thickness(0, 0, 10, 0);
        header.Children.Add(badge);
        _clear = ControlButton("×", "Clear video " + number, clear);
        _clear.FontSize = 19;
        _clear.Width = 31;
        _clear.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(_clear, Dock.Right);
        header.Children.Add(_clear);
        var change = ControlButton("Open…", "Choose file for video " + number, choose);
        DockPanel.SetDock(change, Dock.Right);
        header.Children.Add(change);
        _title = Label("Video " + number);
        _title.FontWeight = FontWeights.SemiBold;
        _title.Margin = new Thickness(0, 0, 10, 0);
        header.Children.Add(_title);

        var transport = new DockPanel { Margin = new Thickness(8, 6, 8, 7) };
        DockPanel.SetDock(transport, Dock.Bottom);
        layout.Children.Add(transport);
        _play = ControlButton("Play", "Play or pause video " + number, () => SetPaused(!_paused && Engine?.State != PlaybackState.Ended && !Failed));
        _play.Width = 62;
        transport.Children.Add(_play);
        _sound = ControlButton("Listen", "Listen to video " + number, selectAudio);
        _sound.Width = 65;
        DockPanel.SetDock(_sound, Dock.Right);
        transport.Children.Add(_sound);
        _time = Label("00:00 / 00:00", 12);
        _time.Foreground = ColorOf("Muted");
        _time.Margin = new Thickness(6, 0, 8, 0);
        DockPanel.SetDock(_time, Dock.Right);
        transport.Children.Add(_time);
        _seek.Margin = new Thickness(10, 0, 5, 0);
        _seek.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => _dragging = true), true);
        _seek.AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => CommitSeek()), true);
        _seek.LostMouseCapture += (_, _) => CommitSeek();
        _seek.ValueChanged += (_, _) =>
        {
            if (_updating || Engine == null) return;
            _time.Text = Times((long)_seek.Value, Engine.Length);
            if (!_dragging) Engine.Seek((long)_seek.Value);
        };
        transport.Children.Add(_seek);

        var stage = new Grid { Background = new SolidColorBrush(Color.FromRgb(6, 13, 23)) };
        layout.Children.Add(stage);
        var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stage.Children.Add(empty);
        _choose = ControlButton("+   Choose video", "Open local video " + number, choose);
        _choose.Height = 36;
        _choose.Width = 152;
        _choose.Foreground = ColorOf("Accent");
        empty.Children.Add(_choose);
        _info = Label("or drop a file here");
        _info.Foreground = ColorOf("Muted");
        _info.MaxWidth = 320;
        _info.TextWrapping = TextWrapping.Wrap;
        _info.TextAlignment = TextAlignment.Center;
        _info.HorizontalAlignment = HorizontalAlignment.Center;
        _info.Margin = new Thickness(0, 9, 0, 0);
        empty.Children.Add(_info);
        stage.Children.Add(_screen);
        Clear();
    }

    private static string Times(long time, long length)
    {
        static string Clock(long ms)
        {
            var t = TimeSpan.FromMilliseconds(Math.Clamp(ms, 0, 31536000000000L));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        }
        return Clock(time) + " / " + Clock(length);
    }

    internal void SetAudio(bool selected, int volume)
    {
        Audible = selected;
        _volume = Math.Clamp(volume, 0, 100);
        ApplyVolume();
        BorderBrush = ColorOf(selected ? "Accent" : "Line");
        _sound.Content = selected ? "Sound" : "Listen";
        _sound.Background = ColorOf(selected ? "Accent" : "Line");
        _sound.Foreground = ColorOf(selected ? "Panel" : "Ink");
    }

    private void ApplyVolume() => Engine?.Volume(Audible ? _volume : 0, !Audible);

    internal void Open(string path, long position = 0, bool paused = false)
    {
        if (_disposed) return;
        Stop();
        _path = path;
        Failed = false;
        _paused = paused;
        _resume = Math.Max(0, position);
        _started = Environment.TickCount64;
        _opening = true;
        _title.Text = Path.GetFileName(path);
        _title.ToolTip = _title.Text;
        _play.IsEnabled = _clear.IsEnabled = _sound.IsEnabled = true;
        _play.Content = paused ? "Play" : "Pause";
        _info.Text = "Opening video…";
        _choose.Visibility = Visibility.Collapsed;
        if (_screen.Handle != 0) Begin();
    }

    private void Begin()
    {
        _opening = false;
        try
        {
            if (_path == null || !MultiVideoWindow.IsVideo(_path)) { Fail(); return; }
            Engine = new PlaybackEngine(_screen.Handle, _testing) { Decoder = _decoder };
            // Independent sample levels keep the inactive panes silent even on shared Windows audio sessions.
            if (!_testing) Engine.EnableSound(new SoundProfile { Enabled = true });
            ApplyVolume();
            if (!Engine.Play(new MediaItem(_path, _title.Text), _hardware)) { Fail(); return; }
            ApplyVolume();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or
            UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { Fail(); }
    }

    internal void SetPaused(bool pause)
    {
        if (_disposed || _path == null) return;
        if (Failed || Engine?.State is PlaybackState.Ended or PlaybackState.Stopped)
        {
            if (!pause) Open(_path);
            return;
        }
        _paused = pause;
        if (Engine?.State is PlaybackState.Playing or PlaybackState.Paused) Engine.Pause(pause);
        _play.Content = pause ? "Play" : "Pause";
    }

    internal void Seek(long milliseconds)
    {
        if (Engine?.Seekable == true) Engine.Seek(milliseconds);
    }

    private void CommitSeek()
    {
        if (!_dragging) return;
        _dragging = false;
        Seek((long)_seek.Value);
    }

    internal void Refresh()
    {
        if (_disposed || _path == null || Failed) return;
        long elapsed = Environment.TickCount64 - _started;
        if (_opening && _screen.Handle != 0) Begin();
        if (Engine == null)
        {
            if (elapsed > 4000) Fail();
            return;
        }
        var state = Engine.State;
        if (state == PlaybackState.Error || state == PlaybackState.Stopped && elapsed > 2000 ||
            !_displayed && state is PlaybackState.Opening or PlaybackState.Idle or PlaybackState.Buffering && elapsed > 25000)
        { Fail(); return; }
        if (state == PlaybackState.Ended)
        {
            if (!_displayed && Engine.Length == 0) { Fail(); return; }
            _play.Content = "Replay";
            _seek.IsEnabled = false;
            _screen.Visibility = Visibility.Hidden;
            _info.Text = "Video ended · Press Replay to start again.";
            _previous = state;
            return;
        }
        if (state is not (PlaybackState.Playing or PlaybackState.Paused)) return;
        if (_previous != state) ApplyVolume();
        _previous = state;
        if (_resume > 0 && Engine.Seekable)
        {
            if (_resume < Engine.Length) Engine.Seek(_resume);
            _resume = 0;
        }
        if (Engine.HasVideo)
        {
            _displayed = true;
            _screen.Visibility = Visibility.Visible;
            if (_paused != (state == PlaybackState.Paused)) Engine.Pause(_paused);
        }
        else if (elapsed > 8000) { Fail(); return; }
        _play.Content = _paused ? "Play" : "Pause";
        if (_dragging) return;
        _updating = true;
        try
        {
            long time = Engine.Time, length = Engine.Length;
            _seek.Maximum = Math.Max(1, length);
            _seek.IsEnabled = Engine.Seekable;
            _seek.Value = Math.Min(_seek.Maximum, time);
            _time.Text = Times(time, length);
        }
        finally { _updating = false; }
    }

    private void Fail()
    {
        Stop();
        Failed = true;
        _info.Text = "Cannot play this file. Check the format and location.";
        _play.Content = "Retry";
        _choose.Visibility = Visibility.Visible;
    }

    private void Stop()
    {
        _opening = _paused = _dragging = _displayed = false;
        _previous = PlaybackState.Idle;
        Engine?.Dispose();
        Engine = null;
        _screen.Visibility = Visibility.Hidden;
        _seek.IsEnabled = false;
        _seek.Value = 0;
        _time.Text = "00:00 / 00:00";
    }

    internal void Clear()
    {
        Stop();
        Failed = false;
        _path = null;
        _title.Text = "Video " + (_index + 1);
        _title.ToolTip = null;
        _play.IsEnabled = _clear.IsEnabled = _sound.IsEnabled = false;
        _play.Content = "Play";
        _choose.Visibility = Visibility.Visible;
        _info.Text = "or drop a file here";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Clear();
        _screen.Dispose();
    }
}
