using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private Window? _mini, _musicView;
    private WindowState _miniRestore;
    private TextBlock? _miniTitle, _miniTime, _musicHeading, _lyricPrevious, _lyricCurrent, _lyricNext;
    private Button? _miniToggle;
    private ProgressBar? _miniProgress;
    private MusicSpectrum? _spectrum;
    private SpectrumBars? _spectrumBars;
    private Lyric[] _lyrics = [];
    private int _lyricIndex;

    private Button MusicButton(string label, Action? action, bool highlight = false)
    {
        var button = new Button
        {
            Style = (Style)FindResource(highlight ? "Action" : "Secondary"),
            Content = label, Margin = new Thickness(0,0,6,0), Padding = new Thickness(13,0,13,0), Height = 36
        };
        if (action != null) button.Click += (_, _) => action();
        return button;
    }

    private void ShowMiniPlayer()
    {
        if (_mini != null) { _mini.Activate(); return; }
        if (!_active || _music != true) { Notice("Play a song to open the mini player."); return; }
        var body = new StackPanel { Margin = new Thickness(16,13,10,14) };
        var heading = new DockPanel { Margin = new Thickness(0,0,6,10) };
        _miniTime = new TextBlock { Foreground = Muted, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(_miniTime, Dock.Right);
        heading.Children.Add(_miniTime);
        _miniTitle = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0,0,10,0) };
        heading.Children.Add(_miniTitle);
        body.Children.Add(heading);
        _miniProgress = new ProgressBar { Minimum = 0, Maximum = 1, Height = 6, Cursor = Cursors.Hand, BorderThickness = new Thickness(0),
            Foreground = Accent, Background = (Brush)FindResource("TrackBase"), Margin = new Thickness(0,0,6,13) };
        _miniProgress.MouseLeftButtonDown += (s, e) =>
        {
            if (s is ProgressBar { ActualWidth: > 0 } seek && _engine?.Seekable == true)
                _engine.Seek((long)(_engine.Length * e.GetPosition(seek).X / seek.ActualWidth));
        };
        body.Children.Add(_miniProgress);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(MusicButton("Previous", () => Move(-1)));
        _miniToggle = MusicButton("Pause", () => PlayPause(this, new RoutedEventArgs()), true);
        _miniToggle.MinWidth = 80;
        buttons.Children.Add(_miniToggle);
        buttons.Children.Add(MusicButton("Next", () => Move(1)));
        buttons.Children.Add(MusicButton("Restore", () => _mini?.Close()));
        body.Children.Add(buttons);
        var mini = _mini = new Window
        {
            Title = "CC Player · Mini", Style = (Style)FindResource("BaseWindow"),
            Topmost = true, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStyle = WindowStyle.ToolWindow, Content = body, SizeToContent = SizeToContent.WidthAndHeight
        };
        mini.ContentRendered += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            mini.Left = area.Right - mini.ActualWidth - 18;
            mini.Top = area.Bottom - mini.ActualHeight - 18;
        };
        mini.MouseWheel += VolumeWheel;
        mini.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) mini.Close();
            else if (e.Key == Key.Space) { PlayPause(this, new RoutedEventArgs()); e.Handled = true; }
        };
        void Restored(object? sender, EventArgs e)
        {
            if (WindowState != WindowState.Minimized) mini.Close();
        }
        mini.Closed += (_, _) =>
        {
            StateChanged -= Restored;
            _mini = null;
            _miniTitle = _miniTime = null;
            _miniToggle = null;
            _miniProgress = null;
            if (_audioClosing) return;
            if (WindowState == WindowState.Minimized) WindowState = _miniRestore;
            Activate();
        };
        _miniRestore = WindowState;
        RefreshMini();
        mini.Show();
        WindowState = WindowState.Minimized;
        StateChanged += Restored;
    }

    private void RefreshMini()
    {
        if (_mini == null || _engine == null) return;
        if (_music != true) { _mini.Close(); return; }
        _miniTitle!.Text = Current?.Title ?? "CC Player";
        _miniTitle.MaxWidth = 188;
        _miniTime!.Text = $"{Clock(_engine.Time)}   ·   {VolumeLabel.Text}";
        _miniToggle!.Content = _engine.State == PlaybackState.Paused ? "Play" : "Pause";
        _miniProgress!.Value = Math.Clamp(_engine.Time / (double)Math.Max(1, _engine.Length), 0, 1);
    }

    private void ShowMusicView()
    {
        if (_musicView != null) { _musicView.Activate(); return; }
        if (Current is not { IsLocal: true, IsAudio: true }) { Notice("Play a local song to see lyrics and spectrum."); return; }
        var panel = new StackPanel { Margin = new Thickness(24,18,24,20) };
        var dialog = _musicView = Dialog("Lyrics & spectrum", panel);
        TextBlock Label(double size, Brush color, double gap, double max)
        {
            var label = new TextBlock
            {
                FontSize = size, Foreground = color, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0,gap,0,0), MaxHeight = max, MinHeight = size * 1.5
            };
            panel.Children.Add(label);
            return label;
        }
        _musicHeading = Label(16, Accent, 0, 27);
        _spectrumBars = new SpectrumBars { Height = 112, Margin = new Thickness(0,18,0,0) };
        panel.Children.Add(_spectrumBars);
        _lyricPrevious = Label(14, Muted, 18, 45);
        _lyricCurrent = Label(22, (Brush)FindResource("Ink"), 9, 100);
        _lyricCurrent.FontWeight = FontWeights.SemiBold;
        _lyricNext = Label(14, Muted, 9, 45);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0,20,0,0) };
        actions.Children.Add(MusicButton("Open LRC", () =>
        {
            var open = new OpenFileDialog { Title = "Open synchronized lyrics", Filter = "LRC lyrics|*.lrc" };
            if (open.ShowDialog(dialog) == true) { CancelLyrics(); LoadLyrics(open.FileName); }
        }));
        actions.Children.Add(MusicButton("Play / pause", () => PlayPause(this, new RoutedEventArgs()), true));
        actions.Children.Add(MusicButton("Next", () => Move(1)));
        panel.Children.Add(actions);
        dialog.Closed += (_, _) =>
        {
            _musicView = null;
            _spectrum?.Dispose();
            _spectrum = null;
            _spectrumBars = null;
            _musicHeading = _lyricCurrent = _lyricPrevious = _lyricNext = null;
            _lyrics = [];
            UpdateMusicClock();
        };
        PrepareMusicView(Current);
        UpdateMusicClock();
        dialog.Show();
    }

    private void PrepareMusicView(MediaItem? item)
    {
        _spectrum?.Dispose();
        _spectrum = null;
        _spectrumBars!.Set(null);
        _musicHeading!.Text = item?.Title ?? "CC Player";
        _lyrics = [];
        _lyricPrevious!.Text = _lyricNext!.Text = "";
        if (_engine == null || item is not { IsLocal: true, IsAudio: true })
        {
            _lyricCurrent!.Text = "Play a local song to follow its lyrics.";
            return;
        }
        try { _spectrum = new MusicSpectrum(_engine, item, Surface.Handle); }
        catch (InvalidOperationException) { _spectrum = null; }
        string path = Path.ChangeExtension(item.Source, ".lrc");
        if (!File.Exists(path) && !_prefs.PrivateMode) path = TimedLyrics.Cache(item.Source);
        if (File.Exists(path)) LoadLyrics(path);
        else _lyricCurrent!.Text = "Open an LRC file or place it beside the song with the same name.";
    }

    private void LoadLyrics(string path)
    {
        _lyricIndex = -2;
        _lyrics = [];
        _lyricPrevious!.Text = _lyricNext!.Text = "";
        try
        {
            _lyrics = Lyric.Read(path);
            if (_lyrics.Length == 0) _lyricCurrent!.Text = "No timed lyrics found.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        { _lyricCurrent!.Text = "Unable to read these lyrics."; }
    }

    private void DrawMusicView()
    {
        if (_musicView == null || _engine == null) return;
        _spectrumBars!.Set(_spectrum?.Levels(_engine.State == PlaybackState.Playing));
        if (_lyrics.Length == 0) return;
        int index = Lyric.At(_lyrics, _engine.Time);
        if (_lyricIndex == index) return;
        _lyricIndex = index;
        _lyricPrevious!.Text = index > 0 ? _lyrics[index - 1].Text : "";
        _lyricCurrent!.Text = index >= 0 ? _lyrics[index].Text : "…";
        _lyricNext!.Text = index + 1 < _lyrics.Length ? _lyrics[index + 1].Text : "";
    }

    private sealed class SpectrumBars : FrameworkElement
    {
        private readonly Brush _gradient = new LinearGradientBrush(Color.FromRgb(78,228,185), Color.FromRgb(50,105,221), 90);
        private double[]? _bands;
        internal void Set(double[]? bands) { _bands = bands; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            if (_bands == null || ActualWidth < 100) return;
            double width = ActualWidth / _bands.Length;
            for (int i = 0; i < _bands.Length; i++)
            {
                double height = Math.Max(3, _bands[i] * ActualHeight);
                dc.DrawRoundedRectangle(_gradient, null, new Rect(i * width + 2, ActualHeight - height, width - 4, height), 3, 3);
            }
        }
    }
}
