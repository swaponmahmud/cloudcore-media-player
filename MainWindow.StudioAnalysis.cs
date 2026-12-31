using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private async Task<Cue[]> StudioSpeech(MediaItem item, CancellationToken token)
    {
        string transcript = await CaptionServices.TranscribeAsync(item.Source, _prefs, token);
        return await Task.Run(() => CaptionIO.Parse(transcript), token);
    }

    private void StudioAlign(MediaItem item)
    {
        if (!item.IsLocal) { Notice("Open a local video or song first."); return; }
        if (!StudioConfigured(true) || Current != item) return;
        var original = _primaryCues;
        if (original.Length == 0)
        {
            var picker = new OpenFileDialog { Title = "Choose subtitles in the spoken language", Filter = "SRT or WebVTT|*.srt;*.vtt" };
            if (picker.ShowDialog(this) != true || Current != item) return;
            var read = CaptionTask(this, "Reading subtitles", token =>
                Task.Run(() => CaptionIO.Read(picker.FileName, _prefs.SubtitleEncoding), token));
            if (read == null) return;
            original = read;
        }
        var aligned = CaptionTask(this, "Aligning subtitles to local Whisper speech", async token =>
        {
            var speech = await StudioSpeech(item, token);
            return await Task.Run(() => StudioAnalysis.Align(original, speech, token), token);
        });
        if (aligned == null || Current != item) return;
        string question = $"Matched {aligned.Matches} unique phrases.\nOffset {aligned.Offset / 1000d:+0.000;-0.000;0} s" +
            $"    ·    Timing scale {aligned.Rate:P3}\n{aligned.Cues.Length} of {original.Length} cues remain.\n\n" +
            "Apply these timings to the primary styled subtitles? This resets the subtitle delay and clears the second " +
            "track. Use Export subtitles to save an SRT copy.";
        if (MessageBox.Show(this, question, "AI subtitle alignment", MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes || Current != item) return;
        _subDelay = 0;
        _engine?.Delay(false, 0);
        ApplyCaptions(item, aligned.Cues, false);
    }

    private void StudioSummary(MediaItem item)
    {
        if (!item.IsLocal) { Notice("Open a local video or song first."); return; }
        var original = _primaryCues;
        if (original.Length == 0 && !StudioConfigured(true) || Current != item) return;
        var panel = new StackPanel { Margin = new Thickness(22, 12, 22, 20) };
        var win = CaptionDialog(this, "AI video summary", panel);
        StudioLabel(panel, original.Length == 0 ? "Transcribe speech with local Whisper and summarize the transcript."
            : "Summarize the current primary styled subtitles.");
        StudioLabel(panel, "This sends text to Ollama at 127.0.0.1:11434. Choose a locally installed model. " +
            "A cloud-backed service could forward your text. Summaries can miss details and do not analyze pictures.");
        StudioLabel(panel, "Local Ollama model");
        var model = StudioField(panel, "llama3.2");
        model.MaxLength = 96;
        var result = StudioResult(panel);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(buttons);
        StudioButton(buttons, "Send text to Ollama", () =>
        {
            string name = model.Text.Trim();
            if (Current != item) { win.Close(); return; }
            var text = CaptionTask(win, "Preparing transcript and generating summary", async token =>
            {
                var cues = original.Length != 0 ? original : await StudioSpeech(item, token);
                return await StudioAnalysis.SummarizeAsync(cues, name, token);
            });
            if (text != null) result.Text = text;
        }, true);
        win.ShowDialog();
    }

    private static TextBox StudioResult(Panel panel)
    {
        StudioLabel(panel, "Result");
        var result = StudioField(panel, "");
        result.IsReadOnly = true;
        result.TextWrapping = TextWrapping.Wrap;
        result.VerticalContentAlignment = VerticalAlignment.Top;
        result.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        result.Height = 160;
        result.Margin = new Thickness(0, 0, 0, 12);
        return result;
    }

    private void StudioIdentify(MediaItem item)
    {
        if (!item.IsLocal) { Notice("Open a local song or video first."); return; }
        if (!StudioConfigured() || Current != item) return;
        var panel = new StackPanel { Margin = new Thickness(22, 12, 22, 20) };
        var win = CaptionDialog(this, "Identify song", panel);
        StudioLabel(panel, "Send up to 12 seconds of audio and your API token to api.audd.io for identification? " +
            "This may include private speech. AudD usage charges may apply. CC Player does not store your token.");
        StudioLabel(panel, "Start in seconds or hh:mm:ss.fff");
        var start = StudioField(panel, StudioJob.Seconds((_engine?.Time ?? 0) / 1000m));
        var key = CaptionKey(panel, "AudD API token for this request");
        var result = StudioResult(panel);
        result.Height = 110;
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(buttons);
        StudioButton(buttons, "Send clip to AudD", () =>
        {
            if (Current != item) { win.Close(); return; }
            string apiKey = key.Password;
            key.Clear();
            var match = CaptionTask(win, "Identifying song", token =>
                StudioAnalysis.IdentifyAsync(item.Source, StudioJob.ParseTime(start.Text), _prefs.Ffmpeg, apiKey, token));
            if (match != null) result.Text = match;
        }, true);
        try { win.ShowDialog(); }
        finally { key.Clear(); }
    }
}
