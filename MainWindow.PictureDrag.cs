using System.Windows;
using System.Windows.Input;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private long _dragOrigin;
    private long? _dragTarget;
    private bool _ignoreClick;

    internal void BeginPictureDrag(Point down)
    {
        CancelClick();
        if (_panning || !PlayingVideo || _engine == null) return;
        if (!_prefs.SingleClickPause && !_prefs.DragPicture) return;
        _clickStart = down;
        _dragOrigin = _engine.Time;
    }

    internal static long DragTime(long initial, long duration, double horizontal, double width)
    {
        // A full width moves two minutes at most. Short files remain precise.
        double span = Math.Min(duration, Math.Clamp(duration / 5d, 15000, 120000));
        return (long)Math.Clamp(Math.Round(initial + horizontal / Math.Max(1, width) * span), 0, Math.Max(0, duration-1));
    }

    private void DragPicture(object sender, MouseEventArgs e)
    {
        if (_clickStart == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { CancelClick(); return; }
        PreviewPictureDrag(e.GetPosition(Stage));
        if (!_dragTarget.HasValue) return;
        if (!Stage.IsMouseCaptured && !Stage.CaptureMouse()) { CancelClick(); return; }
        e.Handled = true;
    }

    internal void PreviewPictureDrag(Point at)
    {
        if (_clickStart is not Point down) return;
        var movement = at-down;
        if (!_dragTarget.HasValue)
        {
            if (_ignoreClick) return;
            if (Math.Abs(movement.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(movement.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _ignoreClick=true;
            if (Math.Abs(movement.X) < Math.Abs(movement.Y)) return;
        }
        if (!_prefs.DragPicture || _panning || !PlayingVideo || _engine?.Seekable!=true) return;
        long target=DragTime(_dragOrigin,_engine.Length,movement.X,Stage.ActualWidth);
        if (_dragTarget==target) return;
        _dragTarget=target;
        ShowHud(target>=_dragOrigin ? "\uE101" : "\uE100", Clock(target)+"  /  "+Clock(_engine.Length),
            target/(double)Math.Max(1,_engine.Length));
    }

    internal bool FinishPictureDrag(Point at)
    {
        if (_clickStart == null) return true;
        PreviewPictureDrag(at);
        long? target=_dragTarget;
        bool moved=_ignoreClick;
        CancelClick();
        if (target.HasValue && PlayingVideo && !_panning && _prefs.DragPicture)
        {
            _resume=0;
            UserSeek(target.Value);
        }
        return moved;
    }
}
