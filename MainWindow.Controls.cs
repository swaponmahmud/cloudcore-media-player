using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.IO;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private static string Clock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
    }
    private void SeekBegin(object sender, MouseButtonEventArgs e)
    {
        if (!_active || !Timeline.IsEnabled || _engine?.Seekable != true) return;
        _drag = true;
        // Track clicks have already moved the slider. Thumb drags retain native capture.
        if (e.Handled) Timeline.CaptureMouse();
        Elapsed.Text = Clock((long)Timeline.Value);
    }

    private void SeekMove(object sender, MouseEventArgs e)
    {
        if (!_drag || !Timeline.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        if (Timeline.Template.FindName("PART_Track", Timeline) is Track track)
        {
            var value = track.ValueFromPoint(e.GetPosition(track));
            if (double.IsFinite(value)) Timeline.Value = Math.Clamp(value, Timeline.Minimum, Timeline.Maximum);
        }
    }

    private void SeekEnd(object sender, MouseButtonEventArgs e)
    {
        if (!_drag) return;
        long target = (long)Timeline.Value;
        CancelSeek();
        UserSeek(target);
    }

    private void SeekLost(object sender, MouseEventArgs e) => _drag = false;

    private void CancelSeek()
    {
        _drag = false;
        if (Timeline.IsMouseCaptured) Timeline.ReleaseMouseCapture();
    }
    private void PreviewTime(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_drag) Elapsed.Text = Clock((long)e.NewValue);
    }
    private void Mute(object? sender, RoutedEventArgs e) { _mute = !_mute; SyncVolume(); ShowVolumeOsd(); }
    private void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return;
        _mute = false;
        SyncVolume();
        if (IsLoaded) ShowVolumeOsd();
    }
    private void SyncVolume()
    {
        int v = (int)Math.Round(Volume.Value);
        MuteButton.Content = _mute || v == 0 ? "\uE74F" : "\uE767";
        VolumeLabel.Text = _mute ? "Mute" : v + "%";
        _engine?.Volume(v, _mute);
        if (IsLoaded && IsPhone) UpdateDeck();
    }

    private int _wheelRemainder;
    private bool FromPlaylist(object? source)
    {
        // The wheel can originate in a row's template, text, or scroll thumb.
        if (source is FrameworkContentElement text) source = text.Parent;
        for (var hit = source as Visual; hit != null && hit != this; hit = VisualTreeHelper.GetParent(hit) as Visual)
        {
            if (hit == Queue) return true;
            if (MusicArt.Child is WinampDeck && hit is Control { Tag: "select" or "scroll" }) return true;
        }
        return false;
    }

    private void VolumeWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0 || FromPlaylist(e.OriginalSource)) return;
        if (Keyboard.Modifiers is ModifierKeys.Control or ModifierKeys.Shift && PlayingVideo)
        {
            PictureWheel(e.Delta, Keyboard.Modifiers == ModifierKeys.Control);
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        // High-resolution wheels can send several smaller deltas per physical notch.
        _wheelRemainder += e.Delta;
        int steps = _wheelRemainder / Mouse.MouseWheelDeltaForOneLine;
        _wheelRemainder %= Mouse.MouseWheelDeltaForOneLine;
        if (steps == 0) return;
        Volume.Value = Math.Clamp(Volume.Value + steps * _prefs.WheelStep, Volume.Minimum, Volume.Maximum);
        // At a limit ValueChanged may not fire, but a wheel step must still unmute.
        if (_mute) { _mute = false; SyncVolume(); }
        ShowVolumeOsd();
        Notice($"Volume {VolumeLabel.Text}", 1100);
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.H)
        { if (!e.IsRepeat) BossKey(); e.Handled=true; return; }
        if (!Queue.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.None && TvKey(e.Key))
        { e.Handled = true; return; }
        if (HandleShortcut(e)) return;
        if (IsReassigned(e)) return;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.G: if (!e.IsRepeat) GoToTime(); break;
                case Key.OemComma: ShowSettings(this, e); break;
                case Key.O: OpenFiles(this, e); break;
                case Key.U: OpenStream(this, e); break;
                case Key.L: ToggleList(this, e); break;
                case Key.T: ChooseTrack(false); break;
                case Key.S: Snapshot(); break;
                default: return;
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.None)
        {
            if (Queue.IsKeyboardFocusWithin && e.Key is Key.Up or Key.Down or Key.Enter or Key.Delete) return;
            switch (e.Key)
            {
                case Key.Enter:
                    if (FromPlaylist(e.OriginalSource) || !_active || _music == true ||
                        _engine is not { HasVideo: true, State: PlaybackState.Playing or PlaybackState.Paused }) return;
                    if (!e.IsRepeat) ToggleFull();
                    break;
                case Key.Space: PlayPause(this, e); break;
                case Key.M: Mute(this, e); break;
                case Key.F: case Key.F11: if (!e.IsRepeat) ToggleFull(); break;
                case Key.Escape: if (_fullscreen) ToggleFull(); else SetList(false); break;
                case Key.Right: case Key.Left:
                    if (_active && _engine != null) UserSeek(_engine.Time + (e.Key == Key.Right ? 10000 : -10000));
                    break;
                case Key.Up: case Key.Down: Volume.Value += e.Key == Key.Up ? 5 : -5; break;
                case Key.PageDown: Move(1); break;
                case Key.PageUp: Move(-1); break;
                case Key.S: StopPlayback(); break;
                default: return;
            }
        }
        else return;
        Reveal();
        e.Handled = true;
    }
    private void StageClick(object sender, MouseButtonEventArgs e)
    {
        if (_panning) _panFrom=e.GetPosition(Stage);
        CancelClick();
        if (e.ClickCount == 2 && _active && !IsPhone)
        {
            StageDouble(e.GetPosition(Stage).X / Math.Max(1, Stage.ActualWidth));
            e.Handled = true;
        }
        else if (e.ClickCount == 2 && !_active && _movie != null) { ChooseFiles(true); e.Handled = true; }
        else if (e.ClickCount == 1 && PlayingVideo && _prefs.SingleClickPause && !_panning)
            _clickStart = e.GetPosition(Stage);
        Focus();
    }
    private void StageMenu(object sender, MouseButtonEventArgs e) { CancelClick(); Reveal(); OptionsMenu(sender, e); }
    private void FullScreen(object sender, RoutedEventArgs e) => ToggleFull();
    private void OnMovement(object sender, MouseEventArgs e) { PanVideo(e); Reveal(); }
    private void Reveal()
    {
        if (_pictureInPicture) return;
        _lastMove = Environment.TickCount64;
        if (IsModern) Controls.Visibility = Visibility.Visible;
        if (_movie != null) MovieTransport.Visibility = Visibility.Visible;
    }
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e)
    {
        if (_fullscreen || PlayingVideo) ToggleFull();
        else WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    private void Quit(object sender, RoutedEventArgs e) => Close();
    private WindowState _beforeMinimize = WindowState.Normal;
    private void WindowChanged(object sender, EventArgs e)
    {
        TrayStateChanged();
        if (WindowState != WindowState.Minimized) _beforeMinimize = WindowState;
        var max = WindowState == WindowState.Maximized;
        MaxButton.Content = max ? "\uE923" : "\uE922";
        MaxButton.ToolTip = max ? "Restore" : "Maximize";
        Frame.Padding = new Thickness(max && !_fullscreen ? 7 : 0);
    }
    private void ShowAbout(object sender, RoutedEventArgs e)
    {
        if (_prepared != null && OfferPrepared()) return;
        if (new AboutWindow { Owner = this }.ShowDialog() == true)
            Dispatcher.InvokeAsync(Close);
    }

    private static void Add(ContextMenu menu, string title, Action action, bool selected = false)
    {
        var item = new MenuItem { Header = T(title), IsChecked = selected };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }
    private static void Line(ContextMenu menu) => menu.Items.Add(new Separator());
    private static void Popup(object sender, ContextMenu menu)
    {
        menu.PlacementTarget = (UIElement)sender;
        menu.Placement = sender is Button ? PlacementMode.Top : PlacementMode.MousePoint;
        menu.IsOpen = true;
    }
    private void OpenMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        Add(menu, "Open files…", () => ChooseFiles(true));
        Add(menu, "Open stream…", () => OpenStream(this, e));
        Add(menu, "Add folder…", () => AddFolder(this, e));
        if (!_prefs.PrivateMode) Add(menu, "Recent files…", ShowRecent);
        menu.PlacementTarget = (Button)sender;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
    private void SpeedMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (float rate in new[] { .25f, .5f, .75f, 1f, 1.25f, 1.5f, 1.75f, 2f, 3f, 4f })
            Add(menu, $"{rate}×", () =>
            {
                if (_active && _engine?.Rate(rate) == false) { Notice("Speed adjustment unavailable for this source."); return; }
                _speed = rate;
                Speed.Content = $"{rate}×";
            }, rate == _speed);
        Popup(sender, menu);
    }
    private void AudioMenu(object sender, RoutedEventArgs e) => TrackMenu(sender, true);
    private void CaptionMenu(object sender, RoutedEventArgs e) => TrackMenu(sender, false);
    private void TrackMenu(object sender, bool audio)
    {
        var menu = new ContextMenu();
        if (audio) AddAudioTools(menu);
        else AddSubtitleTools(menu);
        if (_active && _engine != null)
        {
            var tracks = _engine.Tracks(audio);
            foreach (var track in tracks)
                Add(menu, track.Name, () => { if (!_engine.SelectTrack(audio, track.Id)) Notice("Could not switch tracks."); else if (!audio) ResetSubtitles(); }, track.Selected);
            Line(menu);
            Add(menu, audio ? "Add audio file…" : "Load subtitle file…", () => ChooseTrack(audio));
            var delay = audio ? _audioDelay : _subDelay;
            Add(menu, $"Earlier by 100 ms", () => AdjustDelay(audio, delay - 100));
            Add(menu, $"Later by 100 ms", () => AdjustDelay(audio, delay + 100));
            Add(menu, $"Reset offset ({delay} ms)", () => AdjustDelay(audio, 0));
        }
        Popup(sender, menu);
    }
    private void AdjustDelay(bool audio, int ms)
    {
        if (!audio && HasStyledCaptions) { _subDelay = ms; SubtitleTick(); Notice($"Subtitle offset {ms} ms"); return; }
        if (_engine?.Delay(audio, ms) != true) { Notice("Timing adjustment unavailable."); return; }
        if (audio) _audioDelay = ms; else _subDelay = ms;
        Notice($"{(audio ? "Audio" : "Subtitle")} offset {ms} ms");
    }
    private void ChooseTrack(bool audio)
    {
        if (!_active) { Notice("Open media before adding a track."); return; }
        var d = new OpenFileDialog { Filter = audio ? "Audio|*.mp3;*.aac;*.ac3;*.wav;*.flac;*.ogg;*.opus;*.m4a;*.dts" :
            "Subtitles|*.srt;*.ass;*.ssa;*.vtt;*.sub;*.idx;*.smi" };
        if (d.ShowDialog(this) == true) AttachTrack(d.FileName, audio);
    }
    private void AttachTrack(string path, bool audio)
    {
        if (!audio && _active && Path.GetExtension(path).ToLowerInvariant() is ".srt" or ".vtt")
        { LoadStyledFile(path, false); return; }
        if (!_active || _engine?.AddTrack(path, audio) != true) Notice("Could not add this track.");
        else Notice(audio ? "Audio track added." : "Subtitle file added.");
    }
    private void Snapshot()
    {
        if (_engine?.HasVideo != true) { Notice("Play a video first."); return; }
        var d = new SaveFileDialog { Filter = "PNG image|*.png", FileName = $"CC-Player-{DateTime.Now:yyyyMMdd-HHmmss}.png" };
        if (d.ShowDialog(this) != true) return;
        if (!_engine.Snapshot(d.FileName)) { Notice("Snapshot failed."); return; }
        if (!_prefs.PrivateMode)
        {
            _prefs.Screenshots.Remove(d.FileName);
            _prefs.Screenshots.Insert(0,d.FileName);
            if (_prefs.Screenshots.Count>200) _prefs.Screenshots.RemoveAt(200);
        }
        Notice("Snapshot requested.");
    }
    private void OptionsMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        if (_active)
        {
            Add(menu, "Stop playback", StopPlayback);
            if (_engine?.HasVideo == true)
            {
                Add(menu, $"Snapshot…   {_engine.Resolution}", Snapshot);
                Add(menu, "Original aspect ratio", () => _engine.Aspect(null));
                Add(menu, "Fit to 16:9", () => _engine.Aspect("16:9"));
                Add(menu, "Fit to 4:3", () => _engine.Aspect("4:3"));
            }
            Line(menu);
        }
        Add(menu, "Open files…", () => ChooseFiles(true));
        Add(menu, "Open stream…", () => OpenStream(sender, e));
        Add(menu, "Add folder…", () => AddFolder(sender, e));
        Add(menu, "Playlist", () => ToggleList(sender, e), Playlist.IsVisible);
        AddFeatureMenus(menu);
        Line(menu);
        Add(menu, $"Stream buffer    {_buffer} ms", () =>
        {
            _buffer = _buffer switch { 1000 => 2000, 2000 => 5000, 5000 => 300, _ => 1000 };
            Notice($"Next stream buffer set to {_buffer} ms.");
        });
        Add(menu, "Clear resume history", () =>
        {
            try { _history?.Clear(); Notice("Resume positions cleared."); }
            catch { Notice("Unable to clear resume positions."); }
        });
        Add(menu, "Settings…", () => ShowSettings(sender, e));
        Add(menu, "About CC Player", () => ShowAbout(sender, e));
        Popup(sender, menu);
    }
}
