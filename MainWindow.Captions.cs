using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using CaptionPopup = System.Windows.Controls.Primitives.Popup;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private Cue[] _primaryCues = [], _secondaryCues = [];
    private bool HasStyledCaptions => _primaryCues.Length + _secondaryCues.Length > 0;
    private readonly TextBlock _captionText = new()
    {
        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
        FontWeight = FontWeights.SemiBold, Padding = new Thickness(12, 3, 12, 5),
        Background = new SolidColorBrush(Color.FromArgb(174, 0, 0, 0))
    };
    private CaptionPopup? _captionPopup;

    private string[] SubtitleOptions()
    {
        var options = new List<string>();
        if (PlaybackFilters() is { Length:>0 } filters) options.Add("--audio-filter="+filters);
        void Language(string name, string code)
        {
            if (Array.IndexOf(PreferencesWindow.Languages, code) > 0) options.Add($"--{name}-language={code}");
        }
        Language("audio", _prefs.AudioLanguage);
        Language("sub", _prefs.SubtitleLanguage);
        return options.ToArray();
    }

    private void HideCaptions()
    {
        if (_captionPopup != null) _captionPopup.IsOpen = false;
    }

    internal void ResetSubtitles()
    {
        HideCaptions();
        _captionText.Text = "";
        _primaryCues = [];
        _secondaryCues = [];
    }

    private void RefreshCaptions()
    {
        if (!HasStyledCaptions) { HideCaptions(); return; }
        if (_captionPopup == null)
        {
            // Native video is a child HWND. A normal WPF overlay would be hidden beneath it.
            _captionPopup = new CaptionPopup
            {
                PlacementTarget = this, Placement = PlacementMode.RelativePoint, Child = _captionText,
                AllowsTransparency = true, IsHitTestVisible = false, StaysOpen = true
            };
            LocationChanged += (_, _) => HideCaptions();
            Deactivated += (_, _) => HideCaptions();
            IsVisibleChanged += (_, _) => HideCaptions();
        }
        var family = Fonts.SystemFontFamilies.FirstOrDefault(f => f.Source == _prefs.SubtitleFont);
        _captionText.FontFamily = family ?? new FontFamily("Nirmala UI");
        _captionText.FontSize = _prefs.SubtitleSize;
        _captionText.Foreground = PlayerSkin.Paint(_prefs.SubtitleColor);
        SubtitleTick();
    }

    internal string StyledText(long time)
    {
        string first = CaptionIO.Current(_primaryCues, time), second = CaptionIO.Current(_secondaryCues, time);
        return first.Length == 0 ? second : second.Length == 0 ? first : first + "\n" + second;
    }

    private void SubtitleTick()
    {
        if (_captionPopup == null || !HasStyledCaptions) return;
        if (!IsActive || !IsVisible || WindowState == WindowState.Minimized || !PlayingVideo ||
            !Surface.IsVisible || Surface.ActualWidth < 64 || Surface.ActualHeight < 40)
        { HideCaptions(); return; }
        long time = _engine!.Time - _subDelay;
        string text = StyledText(time);
        if (text.Length == 0) { HideCaptions(); return; }
        _captionText.Text = text;
        double width = Surface.ActualWidth, height = Surface.ActualHeight;
        _captionText.MaxWidth = width * .94;
        _captionText.MaxHeight = height * .85;
        _captionText.Measure(new Size(width, height));
        var point = Surface.TranslatePoint(new Point(), this);
        var size = _captionText.DesiredSize;
        _captionPopup.HorizontalOffset = point.X + (width - size.Width) / 2;
        _captionPopup.VerticalOffset = point.Y + Math.Max(0, height * (1 - _prefs.SubtitleHeight / 100d) - size.Height);
        _captionPopup.IsOpen = true;
    }

    private void AddSubtitleTools(ContextMenu menu)
    {
        Add(menu, "Styled subtitles…", () => PickStyledFile(false), _primaryCues.Length > 0);
        Add(menu, "Second subtitles…", () => PickStyledFile(true), _secondaryCues.Length > 0);
        Add(menu, "Find subtitles online…", () => WithCaptionMedia(FindCaptions));
        Add(menu, "Transcribe locally…", () => WithCaptionMedia(TranscribeCaptions));
        if (_primaryCues.Length > 0)
        {
            Add(menu, "Translate to Bangla…", () => WithCaptionMedia(_ => TranslateCaptions()));
            Add(menu, "Export subtitles as SRT…", () => ExportCaptions(_primaryCues, false));
        }
        if (_secondaryCues.Length > 0)
        {
            Add(menu, "Export second subtitles as SRT…", () => ExportCaptions(_secondaryCues, true));
            Add(menu, "Remove second subtitles", () => { _secondaryCues = []; RefreshCaptions(); });
        }
        if (HasStyledCaptions) Add(menu, "Clear styled subtitles", ResetSubtitles);
        Add(menu, "Subtitle style and language…", () => EditPreferences(this, 2));
        Add(menu, "AI and services…", () => EditPreferences(this, 3));
        Line(menu);
    }

    private void WithCaptionMedia(Action<MediaItem> action)
    {
        if (!_active || Current is not { } item || _engine == null)
        { Notice("Open media first."); return; }
        // Long CPU jobs should not lose their result because the playlist moved on.
        bool resume = item.IsLocal && _engine.State == PlaybackState.Playing;
        if (resume) _engine.Pause(true);
        try { action(item); }
        finally { if (resume && _active && Current == item) _engine?.Pause(false); }
    }

    private void PickStyledFile(bool secondary) => WithCaptionMedia(item =>
    {
        var picker = new OpenFileDialog { Filter = "SubRip and WebVTT|*.srt;*.vtt" };
        if (picker.ShowDialog(this) == true && Current == item) LoadStyledFile(picker.FileName, secondary);
    });

    private void LoadStyledFile(string path, bool secondary)
    {
        if (!_active || Current is not { } item) return;
        var cues = CaptionTask(this, "Reading subtitles", token =>
            Task.Run(() => CaptionIO.Read(path, _prefs.SubtitleEncoding), token));
        if (cues != null) ApplyCaptions(item, cues, secondary);
    }

    internal void ApplyCaptions(MediaItem item, Cue[] cues, bool secondary)
    {
        if (!_active || Current != item) { Notice("The media changed. Load subtitles again."); return; }
        if (secondary) _secondaryCues = cues;
        else
        {
            _engine?.SelectTrack(false, -1);
            _primaryCues = cues;
            _secondaryCues = [];
        }
        RefreshCaptions();
        Notice(item.IsAudio ? "Subtitles ready for SRT export." : $"{cues.Length} subtitle cues loaded.");
    }

    private void ExportCaptions(Cue[] cues, bool secondary)
    {
        var dialog = new SaveFileDialog { Filter = "SubRip subtitles|*.srt", DefaultExt = ".srt",
            FileName = secondary ? "subtitles-2.srt" : "subtitles.srt", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != true) return;
        if (!Path.GetExtension(dialog.FileName).Equals(".srt", StringComparison.OrdinalIgnoreCase))
        { Notice("Choose an SRT file."); return; }
        try
        {
            var adjusted = cues.Where(c => c.End + _subDelay > 0)
                .Select(c => c with { Start = Math.Max(0, c.Start + _subDelay), End = c.End + _subDelay }).ToArray();
            if (adjusted.Length == 0) { Notice("Reset the subtitle offset before exporting."); return; }
            File.WriteAllText(dialog.FileName, CaptionIO.ToSrt(adjusted), new UTF8Encoding(true));
            Notice("SRT subtitles saved.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { Notice("Could not save subtitles. Try another folder."); }
    }

    private Window CaptionDialog(Window owner, string title, StackPanel panel) => new()
    {
        Title = T(title), Owner = owner, Icon = Icon, Style = (Style)FindResource("BaseWindow"),
        WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
        Width = 520, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
        Content = new ScrollViewer { Content = panel, MaxHeight = SystemParameters.WorkArea.Height * .82,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
    };

    private Button CaptionAction(string label, bool primary = true) => new()
    {
        Content = T(label), Style = (Style)FindResource(primary ? "Action" : "Secondary"),
        Margin = new Thickness(8, 0, 0, 0)
    };

    private static PasswordBox CaptionKey(StackPanel panel, string label)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 12, 0, 4) });
        var key = new PasswordBox { Padding = new Thickness(7), MaxLength = 512, Foreground = Brushes.Black,
            Background = Brushes.White, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(key);
        return key;
    }

    private TResult? CaptionTask<TResult>(Window owner, string title, Func<CancellationToken, Task<TResult>> work)
        where TResult : class
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var panel = new StackPanel { Margin = new Thickness(22) };
        var win = CaptionDialog(owner, title, panel);
        panel.Children.Add(new TextBlock { Text = T(title) + "…", FontSize = 17 });
        panel.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 5, Foreground = Accent,
            Margin = new Thickness(0, 15, 0, 20) });
        var cancel = CaptionAction("Cancel", false);
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        panel.Children.Add(cancel);
        TResult? result = null;
        bool done = false;
        void Cancel()
        {
            cancel.IsEnabled = false;
            source.Cancel();
        }
        cancel.Click += (_, _) => Cancel();
        win.Closing += (_, e) => { if (!done) { e.Cancel = true; Cancel(); } };
        win.Loaded += async (_, _) =>
        {
            try
            {
                result = await work(source.Token);
                source.Token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (source.IsCancellationRequested) { result = null; }
            catch (Exception ex)
            {
                result = null;
                if (!source.IsCancellationRequested && win.IsVisible)
                    MessageBox.Show(win, ex is InvalidDataException ? ex.Message :
                        "Could not complete this operation. Check the file or service settings and try again.",
                        T(title), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { done = true; if (win.IsVisible) win.Close(); }
        };
        win.ShowDialog();
        return result;
    }

    private void FindCaptions(MediaItem item)
    {
        string index = _prefs.SubtitleServer?.Trim() ?? "";
        if (index.Length > 0 && !CaptionIO.Allowed(index)) { Notice("Check the subtitle index in Preferences."); return; }
        var panel = new StackPanel { Margin = new Thickness(22) };
        var win = CaptionDialog(this, "Find subtitles online", panel);
        panel.Children.Add(new TextBlock { Text = index.Length == 0 ? "Search OpenSubtitles by title" :
            "Search the index from " + new Uri(index).IdnHost, TextWrapping = TextWrapping.Wrap });
        var query = new TextBox { Text = item.IsLocal ? Path.GetFileNameWithoutExtension(item.Source) : "",
            Foreground = Brushes.Black, Background = Brushes.White, Margin = new Thickness(0, 5, 0, 4),
            MaxLength = 200, Padding = new Thickness(7) };
        panel.Children.Add(query);
        var key = index.Length == 0 ? CaptionKey(panel, "OpenSubtitles API key (used only in this window)") : null;
        var search = CaptionAction("Search");
        search.HorizontalAlignment = HorizontalAlignment.Right;
        search.IsDefault = true;
        panel.Children.Add(search);
        var status = new TextBlock { Text = index.Length == 0 ? "Search sends the entered title to OpenSubtitles." :
            "The index is filtered locally.", Foreground = Muted, Margin = new Thickness(0, 8, 0, 6) };
        panel.Children.Add(status);
        var results = new ListBox { Height = 165, Background = Brushes.White, Foreground = Brushes.Black };
        panel.Children.Add(results);
        var secondary = new CheckBox { Content = "Use as second subtitles", Foreground = win.Foreground,
            Margin = new Thickness(0, 14, 0, 14) };
        panel.Children.Add(secondary);
        var download = CaptionAction("Download and load");
        download.HorizontalAlignment = HorizontalAlignment.Right;
        download.IsEnabled = false;
        panel.Children.Add(download);
        results.SelectionChanged += (_, _) => download.IsEnabled = results.SelectedItem is CaptionResult;
        search.Click += (_, _) =>
        {
            string title = query.Text.Trim();
            if (title.Length == 0 && index.Length == 0) { status.Text = "Enter a title."; return; }
            results.ItemsSource = null;
            var hits = CaptionTask(win, "Searching subtitles", token => CaptionIO.Search(title, index, key?.Password ?? "", token));
            status.Text = hits == null ? "Search did not complete." : $"{hits.Count} results";
            results.ItemsSource = hits;
            if (hits?.Count > 0) results.SelectedIndex = 0;
        };
        download.Click += (_, _) =>
        {
            if (results.SelectedItem is not CaptionResult hit) return;
            var cues = CaptionTask(win, "Downloading subtitles", token => CaptionIO.Download(hit, key?.Password ?? "", token));
            if (cues == null) return;
            ApplyCaptions(item, cues, secondary.IsChecked == true);
            win.Close();
        };
        win.ShowDialog();
        key?.Clear();
    }

    private void TranscribeCaptions(MediaItem item)
    {
        if (!item.IsLocal) { Notice("Open a local file to transcribe."); return; }
        if (string.IsNullOrWhiteSpace(_prefs.Whisper) || string.IsNullOrWhiteSpace(_prefs.Model) ||
            string.IsNullOrWhiteSpace(_prefs.Ffmpeg)) EditPreferences(this, 3);
        if (Current != item || !File.Exists(_prefs.Whisper) || !File.Exists(_prefs.Model) || !File.Exists(_prefs.Ffmpeg))
        { Notice("Select FFmpeg, whisper.cpp and a model in AI and services."); return; }
        var cues = CaptionTask(this, "Transcribing the first audio track locally", async token =>
        {
            string srt = await CaptionServices.TranscribeAsync(item.Source, _prefs, token);
            return await Task.Run(() => CaptionIO.Parse(srt), token);
        });
        if (cues != null) ApplyCaptions(item, cues, false);
    }

    private void TranslateCaptions()
    {
        if (Current is not { } item || _primaryCues.Length == 0) return;
        var original = _primaryCues;
        Uri url;
        try { url = CaptionServices.Endpoint(_prefs.TranslationServer); }
        catch (InvalidDataException ex) { Notice(ex.Message); return; }
        var panel = new StackPanel { Margin = new Thickness(22) };
        var win = CaptionDialog(this, "Translate to Bangla", panel);
        panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text =
            $"Send {original.Length} subtitle cues to this LibreTranslate service?\n\n{url.Scheme}://{url.Authority}\n\n" +
            "Only subtitle text and the optional key are sent. Bengali translations replace the second subtitle track." });
        var key = CaptionKey(panel, "Optional API key for this request");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = CaptionAction("Cancel", false);
        cancel.IsCancel = true;
        var send = CaptionAction("Send and translate");
        send.Click += (_, _) => win.DialogResult = true;
        actions.Children.Add(cancel);
        actions.Children.Add(send);
        panel.Children.Add(actions);
        if (win.ShowDialog() != true || Current != item || original != _primaryCues) { key.Clear(); return; }
        string apiKey = key.Password;
        key.Clear();
        var translated = CaptionTask(this, "Translating to Bangla", token =>
            CaptionServices.TranslateAsync(original.Select(c => c.Text).ToArray(), url.AbsoluteUri, apiKey, token));
        if (translated != null && original == _primaryCues)
            ApplyCaptions(item, original.Select((c, i) => c with { Text = translated[i] }).ToArray(), true);
    }
}
