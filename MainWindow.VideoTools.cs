using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private bool _pictureInPicture, _pipTopmost, _pipPlaylist;
    private Rect _pipBounds;
    private WindowState _pipState;
    private DockPanel? _pipBar;
    private int _rotation;
    private bool _pauseOnRotation;
    private long? _rotatePosition;
    private int? _rotateAudio, _rotateSubtitle;
    internal PlaybackEngine? VideoEngine => _engine;
    internal int VideoRotation => _rotation;
    private readonly PlaybackLoop _loop = new();
    private float _zoom, _brightness = 1, _contrast = 1, _saturation = 1;

    private void VideoToolsReady()
    {
        Timeline.PreviewMouseMove += HoverPosition;
        MovieTransport.PreviewMouseMove += HoverPosition;
        Timeline.MouseLeave += (_, _) => HideThumbnail();
        MovieTransport.MouseLeave += (_, _) => HideThumbnail();
        Deactivated += (_, _) => HideThumbnail();
        AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (_pictureInPicture && e.Key == Key.Escape)
            {
                ExitPictureInPicture();
                e.Handled = true;
            }
        }), true);
    }

    private void VideoToolsTick()
    {
        if (_engine == null || !_active) return;
        if (_pictureInPicture && _music == true) ExitPictureInPicture();
        UpdateVideoFraming();
        if (_rotatePosition is long position && _engine.State==PlaybackState.Playing && (_engine.HasVideo || Current?.IsAudio==true))
        {
            if (position > 0 && _engine.Seekable) _engine.Seek(position);
            if (_rotateAudio is int audio) _engine.SelectTrack(true, audio);
            if (_rotateSubtitle is int subtitle) _engine.SelectTrack(false, subtitle);
            _engine.Delay(true, _audioDelay);
            _engine.Delay(false, _subDelay);
            if (_pauseOnRotation) _engine.Pause(true);
            SyncVolume();
            _pauseOnRotation = false;
            _rotatePosition = null;
            _rotateAudio = _rotateSubtitle = null;
        }
        if (_loop.B != null && _engine is { Seekable: true, State: PlaybackState.Playing } && _loop.RestartAt(_engine.Time) is long target)
            _engine.Seek(target);
    }

    private void VideoToolsStarting(MediaItem item)
    {
        if (item.IsAudio) ExitPictureInPicture();
        ResetPlaybackTools();
    }

    private void VideoToolsStopped()
    {
        ExitPictureInPicture();
        ResetPlaybackTools();
    }

    private void ResetPlaybackTools()
    {
        _loop.Clear();
        ResetFraming();
        ResetClip();
        _pauseOnRotation = false;
        _rotatePosition = null;
        _rotateAudio = _rotateSubtitle = null;
        HideThumbnail();
        _frames.Clear();
        if (_engine == null) return;
        if (_rotation != 0) ReplaceVideoEngine(0);
        if (_zoom != 0) _engine.Zoom(0);
        if (_brightness != 1 || _contrast != 1 || _saturation != 1) _engine.AdjustPicture(1, 1, 1);
        _brightness = _contrast = _saturation = 1;
        _zoom = 0;
    }

    private void VideoToolsClosing()
    {
        CancelBarScan();
        ClipClosing();
        HideThumbnail();
        _bookmarks?.Dispose();
        _ = _previewDecoder.DisposeAsync();
    }

    private void AddVideoTools(ContextMenu menu)
    {
        Add(menu, "Four local videos…", ShowFourVideos);
        Add(menu, "Prioritize 4K / 8K playback", () => {
            _prefs.UhdPriority = !_prefs.UhdPriority;
            UpdateUhdPriority();
            SaveSession();
        }, _prefs.UhdPriority);
        if (!_prefs.PrivateMode) Add(menu, "Screenshot gallery…", () => ShowGallery(true));
        if (!_pictureInPicture)
            Add(menu, "Always on top", () =>
            {
                if (_fullscreen)
                {
                    _previousTopmost = !_previousTopmost;
                    Topmost = _previousTopmost;
                }
                else Topmost = !Topmost;
            }, _fullscreen ? _previousTopmost : Topmost);
        if (!_active || _engine == null || Current == null) return;
        if (PlayingVideo)
        {
            Add(menu, _pictureInPicture ? "Restore full player" : "Picture in picture", TogglePictureInPicture);
            Add(menu, "Zoom and color…", ShowPictureAdjustments);
            Add(menu, "Crop & remove black bars…", ShowFraming);
            AddClipTools(menu);
            Add(menu, "360° mouse pan", TogglePan, _panning);
            if (!_prefs.PrivateMode && Current.IsLocal) Add(menu, "Skip intro & outro…", EpisodeSettings);
            Add(menu, $"Rotate video    {_rotation}°", () =>
            {
                var angles = new ContextMenu();
                foreach (var angle in new[] { 0, 90, 180, 270 })
                    Add(angles, angle == 0 ? "Original orientation" : $"{angle}° clockwise",
                        () => RotateVideo(angle), _rotation == angle);
                Popup(Stage, angles);
            });
            Add(menu, "Next frame", () => _engine?.StepFrame());
        }
        if (_engine.Seekable)
        {
            Line(menu);
            Add(menu, "Set loop start A", SetLoopStart);
            if (_loop.A is long start)
            {
                Add(menu, $"Set loop end B    (A at {Clock(start)})", SetLoopEnd);
                Add(menu, "Clear A–B loop", _loop.Clear);
            }
            if (!_prefs.PrivateMode && Current.IsLocal && !MediaFiles.IsPlaylist(Current.Source))
                Add(menu, "Bookmarks…", ShowBookmarks);
        }
        Line(menu);
        Add(menu, "Media properties…", ShowMediaProperties);
    }

    private void SetLoopStart()
    {
        if (_engine?.Seekable != true) return;
        _loop.Begin(_engine.Time);
        Notice($"Loop start A at {Clock(_engine.Time)}. Choose B to repeat.");
    }

    private void SetLoopEnd()
    {
        if (_engine?.Seekable != true || _loop.A is not long start) return;
        long end = _engine.Time;
        if (!_loop.End(end)) { Notice("Choose a point at least 0.25 seconds after A."); return; }
        _engine.Seek(start);
        Notice($"Repeating {Clock(start)} – {Clock(end)}");
    }

    internal void TogglePictureInPicture()
    {
        if (_pictureInPicture) { ExitPictureInPicture(); return; }
        if (!PlayingVideo) return;
        if (_fullscreen) ToggleFull();
        _pipState = WindowState;
        _pipTopmost = Topmost;
        _pipPlaylist = Playlist.Visibility == Visibility.Visible;
        WindowState = WindowState.Normal;
        _pipBounds = new Rect(Left, Top, Width, Height);
        _pictureInPicture = true;
        SetList(false);
        var bar = new DockPanel { Height = 34, Background = (Brush)FindResource("Panel") };
        void ActionButton(string label, string hint, Action action)
        {
            var button = new Button { Content = label, ToolTip = hint, FontSize = 12, Padding = new Thickness(8, 0, 8, 0) };
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            DockPanel.SetDock(button, Dock.Right);
            button.Click += (_, _) => action();
            bar.Children.Add(button);
        }
        ActionButton("Restore", "Return to the player (Esc)", ExitPictureInPicture);
        ActionButton("Play / pause", "Play or pause (Space)", () => PlayPause(this, new RoutedEventArgs()));
        bar.Children.Add(new TextBlock { Text = "CC Player", Foreground = Accent, Margin = new Thickness(12, 0, 0, 0),
            FontSize = 13, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
        _pipBar = bar;
        Root.Children.Add(bar);
        SetSkinMinimum();
        LayoutPictureInPicture();
        Width = 416;
        Height = 270;
        if (!_testing)
        {
            var work = SystemParameters.WorkArea;
            Left = Math.Max(work.Left, work.Right - Width - 20);
            Top = Math.Max(work.Top, work.Bottom - Height - 20);
        }
        Topmost = true;
    }

    private void LayoutPictureInPicture()
    {
        Header.Visibility = Controls.Visibility = MovieHeader.Visibility = MovieTransport.Visibility = Visibility.Collapsed;
        MinWidth = 272;
        MinHeight = 166;
        Stage.Margin = new Thickness(0);
    }

    private void ExitPictureInPicture()
    {
        if (!_pictureInPicture) return;
        _pictureInPicture = false;
        if (_pipBar != null) Root.Children.Remove(_pipBar);
        _pipBar = null;
        Topmost = _pipTopmost;
        Left = _pipBounds.Left;
        Top = _pipBounds.Top;
        Width = _pipBounds.Width;
        Height = _pipBounds.Height;
        SetSkinMinimum();
        WindowState = _pipState;
        SetList(_pipPlaylist);
        LayoutSkin();
        Reveal();
    }

    private bool ReplaceVideoEngine(int rotation)
    {
        PlaybackEngine replacement;
        try { replacement = new PlaybackEngine(Surface.Handle, _testing, rotation, SubtitleOptions()); }
        catch (InvalidOperationException)
        {
            Notice("Could not initialize the requested video orientation.");
            return false;
        }
        DropIncoming();
        _engine?.Dispose();
        _engine = replacement;
        _geometryApplied = null;
        _nextSizeCheck = 0;
        ConfigureSound(replacement);
        _rotation = rotation;
        ApplyEqualizer();
        return true;
    }

    internal void RotateVideo(int angle)
    {
        if (angle==_rotation || !PlayingVideo) return;
        ReloadPlayback(angle);
    }

    private void ReloadPlayback(int angle)
    {
        if (_engine == null || !_active || Current is not { } item ||
            angle is not (0 or 90 or 180 or 270)) return;
        long position = _engine.Seekable ? _engine.Time : 0;
        bool paused = _engine.State == PlaybackState.Paused;
        int? SelectedTrack(bool audio) => _engine.Tracks(audio).Where(t=>t.Selected).Select(t=>(int?)t.Id).FirstOrDefault();
        var audio = SelectedTrack(true);
        var subtitle = SelectedTrack(false);
        if (!ReplaceVideoEngine(angle)) return;
        _loaded = false;
        _resume = 0;
        _skipIntro = false;
        _rotatePosition = position;
        _rotateAudio = audio;
        _rotateSubtitle = subtitle;
        _pauseOnRotation = paused;
        _engine.TrackOptions = SubtitleOptions();
        if (paused) _engine.Volume(0, true);
        _engine.Decoder = _prefs.Decoder;
        if (!_engine.Play(item, angle == 0 && _hardware, _buffer)) { Failed(); return; }
        _engine.Rate(_speed);
        if (!paused) SyncVolume();
        _engine.Zoom(_zoom);
        _engine.AdjustPicture(_brightness, _contrast, _saturation);
        Notice(angle == 0 ? "Original orientation" : $"Rotated {angle}° clockwise");
    }
}
