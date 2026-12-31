using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private string _studioModel = "", _studioUpscaler = "";

    private void AddStudioTools(ContextMenu menu)
    {
        Add(menu, "Trim or convert video…", () => StudioEditor(StudioMode.Video));
        Add(menu, "Trim or convert audio…", () => StudioEditor(StudioMode.Audio));
        Add(menu, "Extract MP3…", () => StudioEditor(StudioMode.Extract));
        Add(menu, "Recover damaged video…", () => StudioEditor(StudioMode.Recover));
        Add(menu, "Karaoke, surround and AI audio…", () => StudioEditor(StudioMode.Audio, StudioEffect.Karaoke));
        Add(menu, "AI upscale video 2×…", () => StudioEditor(StudioMode.Upscale));
        Line(menu);
        Add(menu, "AI align subtitles…", () => WithCaptionMedia(StudioAlign));
        Add(menu, "AI summarize video…", () => WithCaptionMedia(StudioSummary));
        Add(menu, "Identify song with AudD…", () => WithCaptionMedia(StudioIdentify));
        Add(menu, "Component Manager…", ShowComponents);
        Add(menu, "FFmpeg and AI settings…", () => EditPreferences(this, 3));
    }

    private bool StudioConfigured(bool speech = false)
    {
        bool Ready() => File.Exists(_prefs.Ffmpeg) && (!speech || File.Exists(_prefs.Model) && File.Exists(_prefs.Whisper));
        if (!Ready())
        {
            var action = MessageBox.Show(this, "Install the missing tools with Component Manager? Choose No to select existing files.",
                "Studio setup", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (action == MessageBoxResult.Yes) ShowComponents();
            else if (action == MessageBoxResult.No) EditPreferences(this, 3);
            else return false;
        }
        if (Ready()) return true;
        Notice(speech ? "Set FFmpeg, whisper.cpp and a model in AI and services." : "Choose ffmpeg.exe in AI and services.");
        return false;
    }

    private static TextBlock StudioLabel(Panel panel, string text)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 5) };
        panel.Children.Add(label);
        return label;
    }

    private static TextBox StudioField(Panel panel, string value)
    {
        var box = new TextBox { Text = value, Padding = new Thickness(7), Foreground = Brushes.Black,
            Background = Brushes.White, VerticalContentAlignment = VerticalAlignment.Center, MinWidth = 120 };
        panel.Children.Add(box);
        return box;
    }

    private static ComboBox StudioChoices(Panel panel, string[] choices, int selected = 0)
    {
        var box = new ComboBox { ItemsSource = choices, SelectedIndex = selected, Padding = new Thickness(7),
            Foreground = Brushes.Black, Background = Brushes.White };
        panel.Children.Add(box);
        return box;
    }

    private Button StudioButton(Panel panel, string label, Action action, bool primary = false)
    {
        var button = CaptionAction(label, primary);
        button.Click += (_, _) => action();
        panel.Children.Add(button);
        return button;
    }

    private TextBox StudioPick(Window win, Panel panel, string label, string value, string filter)
    {
        StudioLabel(panel, label);
        var row = new DockPanel();
        panel.Children.Add(row);
        var pick = CaptionAction("Browse…", false);
        DockPanel.SetDock(pick, Dock.Right);
        row.Children.Add(pick);
        var box = StudioField(row, value);
        pick.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = filter, Title = label };
            if (dialog.ShowDialog(win) == true) box.Text = dialog.FileName;
        };
        return box;
    }

    private void StudioEditor(StudioMode mode, StudioEffect initial = StudioEffect.None)
    {
        if (!StudioConfigured()) return;
        if (_active && Current is { IsLocal: true }) WithCaptionMedia(item => ShowStudioEditor(mode, initial, item));
        else ShowStudioEditor(mode, initial, null);
    }

    private void ShowStudioEditor(StudioMode mode, StudioEffect initial, MediaItem? item)
    {
        bool repair = mode == StudioMode.Recover, upscale = mode == StudioMode.Upscale;
        var panel = new StackPanel { Margin = new Thickness(22, 10, 22, 22) };
        var win = CaptionDialog(this, mode switch
        {
            StudioMode.Recover => "Recover damaged video", StudioMode.Extract => "Extract MP3",
            StudioMode.Upscale => "AI upscale video", StudioMode.Video => "Video studio", _ => "Audio studio"
        }, panel);
        var source = StudioPick(win, panel, "Local media file", item?.Source ?? "", "Media files|*.*");
        var formats = StudioJob.Formats(mode);
        StudioLabel(panel, "Save a new file as");
        var format = StudioChoices(panel, formats.Select(f => f.ToUpperInvariant()).ToArray());
        format.IsEnabled = formats.Length > 1;
        if (repair)
            StudioLabel(panel, "MKV copies readable packets without re-encoding. MP4 re-encodes surviving frames. " +
                "Recovery is partial and requires a readable container.");
        var time = new StackPanel { Visibility = repair ? Visibility.Collapsed : Visibility.Visible };
        panel.Children.Add(time);
        StudioLabel(time, "Start and end in seconds or hh:mm:ss.fff" + (upscale ? "" : "  ·  Leave end blank for full length"));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        time.Children.Add(row);
        decimal position = item == null ? 0 : (_engine?.Time ?? 0) / 1000m;
        var from = StudioField(row, upscale ? StudioJob.Seconds(position) : "0");
        row.Children.Add(new TextBlock { Text = "  →  ", VerticalAlignment = VerticalAlignment.Center });
        var to = StudioField(row, upscale ? StudioJob.Seconds(position + 10) : "");
        from.Width = to.Width = 132;
        if (item != null)
        {
            var set = StudioButton(row, "Start here", () =>
            {
                from.Text = StudioJob.Seconds(position);
                if (upscale) to.Text = StudioJob.Seconds(position + 10);
            });
            set.ToolTip = "Use the current playback position";
            source.TextChanged += (_, _) => set.IsEnabled = source.Text == item.Source;
        }

        var effects = new StackPanel { Visibility = repair || upscale ? Visibility.Collapsed : Visibility.Visible };
        panel.Children.Add(effects);
        StudioLabel(effects, "Audio effect");
        var effect = StudioChoices(effects, ["Original", "Karaoke · reduce centered vocals", "Normalize loudness · −16 LUFS",
            "3D surround · 5.1 upmix", "Headphone virtualizer", "AI noise reduction", "AI voice enhancement"], (int)initial);
        var models = new StackPanel();
        effects.Children.Add(models);
        var model = StudioPick(win, models, "Trusted RNNoise model", _studioModel, "RNNoise model|*.rnnn;*.model|All files|*.*");
        void SetEffect()
        {
            var selected = (StudioEffect)effect.SelectedIndex;
            models.Visibility = selected is StudioEffect.NoiseReduction or StudioEffect.Voice ? Visibility.Visible : Visibility.Collapsed;
            if (selected == StudioEffect.Surround && mode == StudioMode.Audio && format.SelectedIndex == 0)
                format.SelectedIndex = Array.IndexOf(formats, "flac");
        }
        SetEffect();
        effect.SelectionChanged += (_, _) => SetEffect();
        TextBox? upscaler = null;
        if (upscale)
        {
            upscaler = StudioPick(win, panel, "Trusted Real-ESRGAN NCNN Vulkan executable", _studioUpscaler,
                "Real-ESRGAN|realesrgan-ncnn-vulkan.exe");
            StudioLabel(panel, "Local 2× animation model · 24 fps MP4 · Input up to 1080p. Requires Vulkan, the " +
                "realesr-animevideov3-x2 model and several GB of free space. Start with a short clip.");
        }

        var status = StudioLabel(panel, "Uses the first audio and video tracks. The original stays unchanged.");
        status.Foreground = Muted;
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        panel.Children.Add(buttons);
        StudioScratch? scratch = null;
        PlaybackEngine? player = null;
        void Stop()
        {
            player?.Dispose();
            player = null;
            scratch?.Dispose();
            scratch = null;
        }
        void Run(bool preview)
        {
            Stop();
            try
            {
                _studioModel = model.Text.Trim();
                _studioUpscaler = upscaler?.Text.Trim() ?? _studioUpscaler;
                decimal start = StudioJob.ParseTime(from.Text);
                decimal? end = string.IsNullOrWhiteSpace(to.Text) ? null : StudioJob.ParseTime(to.Text);
                var job = new StudioJob(mode, source.Text.Trim(), formats[format.SelectedIndex], start, end,
                    (StudioEffect)effect.SelectedIndex, _studioModel, _studioUpscaler);
                string target;
                if (preview)
                {
                    scratch = new StudioScratch();
                    job = job with { Mode = StudioMode.Audio, Format = "wav", End = Math.Min(end ?? start + 12, start + 12) };
                    target = Path.Combine(scratch.Path, "preview.wav");
                }
                else
                {
                    string ext = "." + job.Format;
                    var save = new SaveFileDialog { Filter = $"{job.Format.ToUpperInvariant()}|*{ext}", DefaultExt = ext,
                        FileName = Path.GetFileNameWithoutExtension(job.Source) + "-" + mode.ToString().ToLowerInvariant() + ext,
                        OverwritePrompt = false };
                    if (save.ShowDialog(win) != true) return;
                    target = save.FileName;
                }
                job.Validate(target);
                var result = CaptionTask(win, preview ? "Preparing audio preview" : "Exporting media",
                    token => StudioRender.ExportAsync(job, target, _prefs.Ffmpeg, token));
                if (result == null) { Stop(); return; }
                if (preview)
                {
                    player = new PlaybackEngine(new WindowInteropHelper(win).Handle, _testing, extraOptions: ["--no-video"]);
                    player.Volume((int)Volume.Value, _mute);
                    if (!player.Play(new MediaItem(result, "Preview"))) throw new InvalidDataException("Cannot play the preview.");
                    status.Text = _mute ? "Player is muted." : "Previewing the first 12 seconds of your selection.";
                }
                else
                {
                    status.Text = "Saved " + result;
                    if (MessageBox.Show(win, status.Text + "\n\nPlay the new file?", win.Title,
                        MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                    {
                        win.Close();
                        Import([result], true);
                    }
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or
                InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
            {
                Stop();
                status.Text = ex is InvalidDataException ? ex.Message : "Check the file paths, access and available space.";
            }
        }
        if (!repair && !upscale)
        {
            StudioButton(buttons, "Preview audio", () => Run(true));
            StudioButton(buttons, "Stop", () => { Stop(); status.Text = "Preview stopped."; });
        }
        StudioButton(buttons, "Export…", () => Run(false), true);
        try { win.ShowDialog(); }
        finally { Stop(); }
    }
}
