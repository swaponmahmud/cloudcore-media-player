using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace CloudCoreMediaPlayer;

public sealed partial class PlaybackEngine
{
    internal double FitScale(double width, double height) =>
        Native.libvlc_video_get_size(Player, 0, out var w, out var h) == 0 && w > 0 && h > 0
        ? Math.Min(width / w, height / h) : 1;
}

public partial class MainWindow
{
    private readonly DispatcherTimer _clickTimer = new();
    private Point? _clickStart;
    private int _zoomDelta, _lightDelta;
    internal PlayerData PlaybackOptions => _prefs;

    private void ShowMediaCenter(object sender, RoutedEventArgs e) => OpenMediaCenter();

    private void CancelClick()
    {
        _clickTimer.Stop();
        _clickStart = null;
        _dragTarget = null;
        _ignoreClick = false;
        if (Stage?.IsMouseCaptured == true) Stage.ReleaseMouseCapture();
    }

    private void StageRelease(object sender, MouseButtonEventArgs e)
    {
        if (_clickStart == null) return;
        if (FinishPictureDrag(e.GetPosition(Stage))) { e.Handled = true; return; }
        if (!_prefs.SingleClickPause) return;
        _clickTimer.Interval = TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime);
        _clickTimer.Start();
    }

    private void CommitClick(object? sender, EventArgs e)
    {
        CancelClick();
        if (PlayingVideo && !_panning && _engine?.State is PlaybackState.Playing or PlaybackState.Paused)
            PlayPause(this, new RoutedEventArgs());
    }

    internal void StageDouble(double fraction)
    {
        CancelClick();
        if (_prefs.EdgeSeek && PlayingVideo && (fraction < 1d/3 || fraction > 2d/3))
        {
            if (_engine?.Seekable == true) UserSeek(_engine.Time + (fraction < .5 ? -10000 : 10000));
            else Notice("This stream does not support seeking.");
        }
        else ToggleFull();
    }

    internal void PictureWheel(int delta, bool zoom)
    {
        if (_engine == null || !PlayingVideo) return;
        ref int remainder = ref (zoom ? ref _zoomDelta : ref _lightDelta);
        remainder += delta;
        int steps = remainder / Mouse.MouseWheelDeltaForOneLine;
        remainder %= Mouse.MouseWheelDeltaForOneLine;
        if (steps == 0) return;
        if (!zoom)
        {
            _brightness = Math.Clamp(_brightness + steps * .05f, 0, 2);
            _engine.AdjustPicture(_brightness, _contrast, _saturation);
            ShowBrightness();
            return;
        }
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(Surface);
        double fit = _engine.FitScale(Surface.ActualWidth * dpi.DpiScaleX, Surface.ActualHeight * dpi.DpiScaleY);
        double next = (_zoom == 0 ? fit : _zoom) * Math.Pow(1.1, steps);
        _zoom = Math.Abs(next-fit) < .001 ? 0 : (float)Math.Clamp(next, .05, Math.Max(4, fit * 2));
        _engine.Zoom(_zoom);
        ShowHud("\uE8A3", _zoom == 0 ? "Fit" : $"Zoom  {_zoom:P0}", _zoom / 4);
    }

    private void ShowBrightness() => ShowHud("\uE706", $"Brightness  {_brightness:P0}", _brightness / 2);

    internal static bool ParseTime(string text, long length, out long target)
    {
        target = 0;
        var parts = text.Trim().Split(':');
        if (parts.Length is < 1 or > 3) return false;
        for (int i=0; i<parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int n) || (i > 0 && n >= 60)) return false;
            target = target * 60 + n;
        }
        target *= 1000;
        return target >= 0 && target < length;
    }

    private void GoToTime()
    {
        if (_engine?.Seekable != true || !_active) { Notice("Open a seekable file first."); return; }
        var item = Current;
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog("Go to time", panel);
        var input = Field(panel, "Seconds, mm:ss or hh:mm:ss", Clock(_engine.Time));
        var note = Hint(panel, "Duration  " + Clock(_engine.Length));
        var go = MusicButton("Go to time", () => {
            if (item != Current || _engine?.Seekable != true) { dialog.Close(); return; }
            if (!ParseTime(input.Text, _engine.Length, out long ms))
            {
                note.Text = "Enter a time before " + Clock(_engine.Length) + ".";
                return;
            }
            dialog.Close();
            UserSeek(ms);
        }, true);
        go.IsDefault = true;
        panel.Children.Add(go);
        dialog.Loaded += (_,_) => { input.Focus(); input.SelectAll(); };
        dialog.ShowDialog();
    }

    private bool QueueVideos(string path)
    {
        var files = PlayerData.FolderVideos(path);
        if (!files.Contains(path, StringComparer.OrdinalIgnoreCase)) return false;
        _folderSource = null;
        var known = _items.Select(i => i.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
            if (known.Add(file)) _items.Add(new MediaItem(file, Path.GetFileNameWithoutExtension(file)));
        Start(_items.IndexOf(_items.First(i => i.Source.Equals(path, StringComparison.OrdinalIgnoreCase))));
        if (files.Count > 1 && !_fullscreen && IsModern) SetList(true);
        return true;
    }

    private void PlaybackSettings()
    {
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog("Playback controls", panel);
        dialog.MaxHeight=SystemParameters.WorkArea.Height-32;
        dialog.Content=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        CheckBox Option(string text, bool enabled)
        {
            var box = new CheckBox { Content = text, Foreground = dialog.Foreground, IsChecked = enabled, Margin = new Thickness(0,0,0,14) };
            panel.Children.Add(box);
            return box;
        }
        var single = Option("Click video to play or pause", _prefs.SingleClickPause);
        var drag = Option("Drag left or right on the video to seek", _prefs.DragPicture);
        var edges = Option("Double-click the sides to skip 10 seconds", _prefs.EdgeSeek);
        var folder = Option("Queue videos from the same folder when opening a file", _prefs.QueueFolder);
        var volume = Field(panel, "Volume change per wheel notch (1–25%)", _prefs.WheelStep.ToString());
        var help = Hint(panel, "Double-click the center for fullscreen. Ctrl + wheel zooms. Shift + wheel adjusts brightness. Ctrl + G jumps to a time.");
        var bar = new WrapPanel { Margin = new Thickness(0,10,0,0) };
        bar.Children.Add(MusicButton("Save", () => {
            if (!int.TryParse(volume.Text, out int step) || step is < 1 or > 25) { help.Text = "Enter a value from 1 to 25."; return; }
            _prefs.SingleClickPause = single.IsChecked == true;
            _prefs.DragPicture = drag.IsChecked == true;
            _prefs.EdgeSeek = edges.IsChecked == true;
            _prefs.QueueFolder = folder.IsChecked == true;
            _prefs.WheelStep = step;
            SaveSession();
            dialog.Close();
        },true));
        bar.Children.Add(MusicButton("Cancel", dialog.Close));
        panel.Children.Add(bar);
        dialog.ShowDialog();
    }
}
