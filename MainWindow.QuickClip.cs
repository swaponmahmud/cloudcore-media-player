using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private ClipMarks _clipMarks = new();
    private Window? _clipEditor;
    private int _clipSession, _clipWindowSession;
    private Action<ClipMarks>? _showClipMarks;
    private bool _clipPicking, _clipClosing;
    private CancellationTokenSource? _clipCancel;
    private Task<string>? _clipWorker;

    private void ResetClip()
    {
        _clipSession++;
        _clipMarks = new();
        // An approved export has its own immutable input and keeps running across playlist changes.
        if (!_clipPicking && _clipCancel == null) _clipEditor?.Close();
    }

    private void ClipClosing()
    {
        _clipClosing = true;
        _clipCancel?.Cancel();
        // The worker has no UI dependencies. Let FFmpeg exit and remove its partial output on shutdown.
        try { _clipWorker?.Wait(TimeSpan.FromSeconds(5)); }
        catch (AggregateException) { }
    }

    private bool CanClip(int session) => session == _clipSession && !_clipClosing && _active &&
        _engine is { } engine && ClipMarks.CanEdit(Current, engine.State, engine.HasVideo, engine.Seekable, engine.Length);

    private void AddClipTools(ContextMenu menu)
    {
        if (_clipCancel != null)
        {
            Add(menu, "View clip export…", () => _clipEditor?.Activate());
            return;
        }
        int session = _clipSession;
        if (!CanClip(session))
        {
            menu.Items.Add(new MenuItem { Header = "Cut clip · requires seekable local video", IsEnabled = false });
            return;
        }
        void Mark(bool start)
        {
            if (!CanClip(session) || _engine == null) { Notice("Open a seekable local video to mark clips."); return; }
            try
            {
                _clipMarks = _clipMarks.Mark(start, _engine.Time, _engine.Length);
                _showClipMarks?.Invoke(_clipMarks);
                Notice(start ? "Clip in · " + ClipMarks.Stamp(_clipMarks.In!.Value) :
                    "Clip out · " + ClipMarks.Stamp(_clipMarks.Out!.Value) + "   ·   Choose Cut & export clip.");
            }
            catch (InvalidDataException ex) { Notice(ex.Message); }
        }
        Add(menu, "Mark clip in" + (_clipMarks.In is long a ? "    " + ClipMarks.Stamp(a) : ""), () => Mark(true));
        Add(menu, "Mark clip out" + (_clipMarks.Out is long b ? "    " + ClipMarks.Stamp(b) : ""), () => Mark(false));
        Add(menu, "Cut & export clip…", () => ShowClipEditor(session));
    }

    private void ShowClipEditor(int session)
    {
        if (!CanClip(session) || Current is not { } item || _engine == null)
        { Notice("Open a seekable local video to cut clips."); return; }
        if (_clipEditor != null)
        {
            if (_clipWindowSession == session || _clipCancel != null || _clipPicking) { _clipEditor.Activate(); return; }
            _clipEditor.Close();
        }

        _clipWindowSession = session;
        long length = _engine.Length;
        var panel = new StackPanel { Margin = new Thickness(20, 10, 20, 20) };
        var win = _clipEditor = CaptionDialog(this, "Cut & export clip", panel);
        var title = StudioLabel(panel, Path.GetFileName(item.Source));
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.FontSize = 17;
        title.FontWeight = FontWeights.SemiBold;
        var clock = StudioLabel(panel, "");
        clock.Foreground = Accent;
        clock.FontSize = 15;
        var controls = new StackPanel();
        panel.Children.Add(controls);
        var playback = new WrapPanel { Margin = new Thickness(-8, 6, 0, 6) };
        controls.Children.Add(playback);
        var pause = StudioButton(playback, "Pause", () =>
        {
            if (CanClip(session)) PlayPause(win, new RoutedEventArgs());
        });

        StudioLabel(controls, "In and out · seconds or hh:mm:ss.fff");
        var fields = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(fields);
        var start = StudioField(fields, "");
        fields.Children.Add(new TextBlock { Text = "   →   ", VerticalAlignment = VerticalAlignment.Center });
        var end = StudioField(fields, "");
        start.Width = end.Width = 175;
        start.MaxLength = end.MaxLength = 18;
        var duration = StudioLabel(controls, "");
        var jump = new WrapPanel { Margin = new Thickness(-8, 4, 0, 4) };
        controls.Children.Add(jump);
        StudioButton(jump, "Go to in", () => Seek(start.Text));
        StudioButton(jump, "Go to out", () => Seek(end.Text));
        StudioButton(jump, "Use video end", () => end.Text = ClipMarks.Stamp(length));
        StudioLabel(controls, "Save format · first video and first audio track");
        var formats = StudioJob.Formats(StudioMode.Video);
        var format = StudioChoices(controls, formats.Select(s => s.ToUpperInvariant()).ToArray());
        var status = StudioLabel(panel, "Playback can continue while you edit and export.");
        status.Foreground = Muted;
        var progress = new ProgressBar { Height = 6, Maximum = 100, Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 8, 0, 0), Foreground = Accent };
        panel.Children.Add(progress);
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(actions);
        string? saved = null;
        var play = StudioButton(actions, "Play saved clip", () =>
        {
            if (saved != null && File.Exists(saved)) { win.Close(); Import([saved], true); }
        });
        play.Visibility = Visibility.Collapsed;
        var cancel = StudioButton(actions, "Cancel export", () => _clipCancel?.Cancel());
        cancel.Visibility = Visibility.Collapsed;
        var export = CaptionAction("Export clip…");
        actions.Children.Add(export);
        bool valid = false, setting = false, closeAfterCancel = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };

        void Refresh()
        {
            bool ready = CanClip(session);
            bool busy = _clipCancel != null;
            controls.IsEnabled = ready && !busy && !_clipPicking;
            export.IsEnabled = controls.IsEnabled && valid;
            cancel.Visibility = progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (!ready)
            {
                clock.Text = session != _clipSession ? "Previous video" : "Waiting for seekable playback…";
                return;
            }
            bool paused = _engine!.State == PlaybackState.Paused;
            pause.Content = paused ? "Play" : "Pause";
            clock.Text = $"{(paused ? "Paused" : "Playing")}  ·  {ClipMarks.Stamp(_engine.Time)} / {ClipMarks.Stamp(length)}";
        }

        void Validate()
        {
            if (setting || session != _clipSession) return;
            valid = false;
            try
            {
                _clipMarks = new(ClipMarks.Parse(start.Text), ClipMarks.Parse(end.Text));
                _clipMarks.Job(item.Source, length, "mp4");
                duration.Text = "Clip length  ·  " + ClipMarks.Stamp(_clipMarks.Out!.Value - _clipMarks.In!.Value);
                valid = true;
            }
            catch (InvalidDataException ex) { duration.Text = ex.Message; }
            Refresh();
        }

        void SetFields(ClipMarks marks)
        {
            if (session != _clipSession) return;
            setting = true;
            start.Text = marks.In is long a ? ClipMarks.Stamp(a) : "";
            end.Text = marks.Out is long b ? ClipMarks.Stamp(b) : "";
            setting = false;
            Validate();
        }

        void SetMark(bool first)
        {
            if (!CanClip(session)) return;
            try
            {
                var marks = first ? new ClipMarks(null, ClipMarks.Parse(end.Text)) : new ClipMarks(ClipMarks.Parse(start.Text));
                SetFields(marks.Mark(first, _engine!.Time, length));
            }
            catch (InvalidDataException ex) { duration.Text = ex.Message; }
        }

        void Seek(string text)
        {
            if (!CanClip(session)) return;
            try
            {
                if (ClipMarks.Parse(text) is long ms && ms >= 0 && ms <= length)
                    UserSeek(Math.Min(ms, length - 1));
                else duration.Text = "Enter a time within the video first.";
            }
            catch (InvalidDataException ex) { duration.Text = ex.Message; }
        }

        async Task Save()
        {
            if (!CanClip(session) || !valid || _clipPicking || _clipCancel != null) return;
            _clipPicking = true;
            Refresh();
            try
            {
                var job = _clipMarks.Job(item.Source, length, formats[format.SelectedIndex]);
                if (!StudioConfigured() || !CanClip(session)) return;
                string ext = "." + job.Format;
                var picker = new SaveFileDialog
                {
                    Title = "Save clip under a new name", Filter = job.Format.ToUpperInvariant() + "|*" + ext,
                    FileName = Path.GetFileNameWithoutExtension(item.Source) + "-clip-" +
                        ClipMarks.Stamp(_clipMarks.In!.Value).Replace(':', '-') + ext,
                    DefaultExt = ext, AddToRecent = !_prefs.PrivateMode, OverwritePrompt = false
                };
                if (picker.ShowDialog(win) != true || !CanClip(session)) return;
                string output = picker.FileName, ffmpeg = _prefs.Ffmpeg;
                job.Validate(output);
                _clipPicking = false;
                saved = null;
                play.Visibility = Visibility.Collapsed;
                using var cancelJob = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _clipCancel = cancelJob;
                status.Text = "Starting export…";
                progress.IsIndeterminate = true;
                Refresh();
                var updates = new Progress<int>(percent =>
                {
                    if (_clipCancel != cancelJob || _clipClosing) return;
                    progress.IsIndeterminate = percent == 0;
                    progress.Value = percent;
                    status.Text = percent >= 99 ? "Checking exported video…" : $"Exporting clip · {percent}%";
                });
                _clipWorker = Task.Run(() => QuickClip.ExportAsync(job, output, ffmpeg, updates, cancelJob.Token));
                saved = await _clipWorker;
                if (!_clipClosing)
                {
                    status.Text = "Saved " + saved;
                    play.Visibility = Visibility.Visible;
                    Notice("Video clip saved.");
                }
            }
            catch (OperationCanceledException) { status.Text = "Export cancelled."; }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or
                ArgumentException or Win32Exception or NotSupportedException or InvalidOperationException)
            {
                status.Text = ex is InvalidDataException ? ex.Message :
                    "Could not export. Check FFmpeg, the new filename, write access and available disk space.";
            }
            finally
            {
                bool changedBeforeSave = _clipPicking && session != _clipSession;
                _clipPicking = false;
                _clipCancel = null;
                _clipWorker = null;
                if (!_clipClosing && win.IsVisible)
                {
                    if (changedBeforeSave) Notice("The video changed before confirmation. No clip was exported.");
                    if (changedBeforeSave || closeAfterCancel) win.Close();
                    else Refresh();
                }
            }
        }

        StudioButton(playback, "Mark in", () => SetMark(true));
        StudioButton(playback, "Mark out", () => SetMark(false));
        StudioButton(playback, "Clear", () => SetFields(new()));
        export.Click += (_, _) => _ = Save();
        _showClipMarks = SetFields;
        start.TextChanged += (_, _) => Validate();
        end.TextChanged += (_, _) => Validate();
        SetFields(_clipMarks.In == null ? new ClipMarks(_engine.Time) : _clipMarks);
        timer.Tick += (_, _) => Refresh();
        win.Closing += (_, e) =>
        {
            if (_clipCancel == null || _clipClosing) return;
            e.Cancel = true;
            closeAfterCancel = true;
            _clipCancel.Cancel();
        };
        win.Closed += (_, _) =>
        {
            timer.Stop();
            _clipEditor = null;
            _showClipMarks = null;
        };
        win.Show();
        timer.Start();
    }
}
