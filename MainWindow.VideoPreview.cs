using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VideoPopup = System.Windows.Controls.Primitives.Popup;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private readonly VideoPreview _previewDecoder = new();
    private readonly Dictionary<long, BitmapSource> _frames = [];
    private readonly Image _previewImage = new() { Width = 192, Height = 108, Stretch = Stretch.Uniform };
    private readonly TextBlock _previewTime = new() { HorizontalAlignment = HorizontalAlignment.Center,
        FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 3, 0, 0) };
    private CancellationTokenSource? _thumbnailRequest;
    private VideoPopup? _thumbnail;
    private long _hoverAt = -1;

    private VideoPopup CreateThumbnail()
    {
        var panel = new StackPanel();
        panel.Children.Add(_previewImage);
        panel.Children.Add(_previewTime);
        return new VideoPopup
        {
            PlacementTarget = this, Placement = PlacementMode.RelativePoint,
            AllowsTransparency = true, IsHitTestVisible = false, StaysOpen = true,
            Child = new Border { Background = (Brush)FindResource("Panel"), BorderBrush = Accent, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(5), Child = panel }
        };
    }

    private void HideThumbnail()
    {
        _thumbnailRequest?.Cancel();
        _thumbnailRequest = null;
        if (_thumbnail != null) _thumbnail.IsOpen = false;
        _hoverAt = -1;
        _previewImage.Source = null;
    }

    private void HoverPosition(object sender, MouseEventArgs e)
    {
        if (_prefs.LowMemory || !PlayingVideo || _engine?.Seekable != true || Current is not { } item || !VideoPreview.Supports(item))
        {
            HideThumbnail();
            return;
        }
        FrameworkElement target;
        if (sender == Timeline) target = Timeline;
        else if (e.OriginalSource is FrameworkElement { ToolTip: "Seek" } seek)
        {
            target = seek;
            ToolTipService.SetIsEnabled(seek, false);
        }
        else { HideThumbnail(); return; }
        if (target.ActualWidth < 1) return;
        double fraction = Math.Clamp(e.GetPosition(target).X / target.ActualWidth, 0, 1);
        long time = (long)(_engine.Length * fraction);
        long key = Math.Min(time / 1000 * 1000, Math.Max(0, _engine.Length - 250));
        _thumbnail ??= CreateThumbnail();
        var point = e.GetPosition(this);
        bool timeOnly=SuppressExtraDecode;
        if (timeOnly && _thumbnailRequest!=null) HideThumbnail();
        _previewImage.Visibility=timeOnly ? Visibility.Collapsed : Visibility.Visible;
        double width=timeOnly ? 86 : 204;
        _thumbnail.HorizontalOffset = Math.Clamp(point.X - width/2, 0, Math.Max(0, ActualWidth - width));
        _thumbnail.VerticalOffset = target.TranslatePoint(new Point(), this).Y - (timeOnly ? 46 : 154);
        _previewTime.Text = Clock(time);
        if (timeOnly)
        {
            _hoverAt=-1;
            _previewImage.Source=null;
            _thumbnail.IsOpen=true;
            return;
        }
        if (_hoverAt == key) return;
        HideThumbnail();
        _hoverAt = key;
        if (_frames.TryGetValue(key, out var cached))
        {
            _previewImage.Source = cached;
            _thumbnail.IsOpen = true;
            return;
        }
        _thumbnailRequest = new CancellationTokenSource();
        _ = LoadThumbnailAsync(item, key, _thumbnailRequest);
    }

    private async Task LoadThumbnailAsync(MediaItem item, long key, CancellationTokenSource pending)
    {
        // A mouse capture can trigger a synchronous WPF move without a UI synchronization
        // context. Only the dispatcher owns the popup, current request and frame cache.
        var ui = Dispatcher;
        BitmapSource? frame = null;
        try
        {
            await Task.Delay(170, pending.Token).ConfigureAwait(false);
            frame = await _previewDecoder.RenderAsync(item, key, pending.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            // Failed and cancelled previews leave playback alone.
        }
        _ = ui.InvokeAsync(() =>
        {
            pending.Dispose();
            if (_thumbnailRequest != pending) return;
            _thumbnailRequest = null;
            if (frame == null || Current != item || !IsVisible || _thumbnail == null)
            {
                HideThumbnail();
                return;
            }
            if (_frames.Count >= 48) _frames.Remove(_frames.Keys.First());
            _frames[key] = frame;
            _previewImage.Source = frame;
            _thumbnail.IsOpen = true;
        });
    }
}
