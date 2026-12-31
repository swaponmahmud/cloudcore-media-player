using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private CancellationTokenSource? _lyricsJob;

    private void CancelLyrics()
    {
        _lyricsJob?.Cancel();
        _lyricsJob = null;
    }

    private void LyricsOptions()
    {
        if (_prefs.PrivateMode) { Notice("Online lyrics are off in private mode."); return; }
        var panel = new StackPanel { Margin = new Thickness(24) };
        var win = Dialog("Synchronized lyrics", panel);
        var box = new CheckBox { Content="Automatically download timed lyrics", IsChecked=_prefs.OnlineLyrics, Foreground=win.Foreground };
        panel.Children.Add(box);
        Hint(panel,"When a local song has no matching .lrc file, CC Player can send artist, title and duration to LRCLIB. For untagged music, use an Artist - Title filename. No audio is uploaded.");
        Hint(panel,"Use for music you have permission to access. Matches are saved in your local player profile. View them in Music tools → Lyrics & spectrum.");
        var bar = new WrapPanel();
        bar.Children.Add(MusicButton("Save", () => {
            _prefs.OnlineLyrics = box.IsChecked==true;
            SaveSession();
            CancelLyrics();
            win.Close();
            if (_prefs.OnlineLyrics && Current?.IsAudio==true) RequestLyrics(true);
        },true));
        bar.Children.Add(MusicButton("Find for this song", () => { win.Close(); RequestLyrics(true); }));
        bar.Children.Add(MusicButton("Cancel", win.Close));
        panel.Children.Add(bar);
        win.ShowDialog();
    }

    private async void RequestLyrics(bool manual)
    {
        if (_testing || _prefs.PrivateMode || !_active || _engine==null ||
            Current is not { IsAudio:true, IsLocal:true } item)
        {
            if (manual) Notice("Play a local song first.");
            return;
        }
        CancelLyrics();
        using var job = _lyricsJob = new CancellationTokenSource();
        try
        {
            string path = Path.ChangeExtension(item.Source,".lrc");
            if (!File.Exists(path)) path=TimedLyrics.Cache(item.Source);
            if (!File.Exists(path))
            {
                if (manual) Notice("Looking for synchronized lyrics…");
                using var reader = _engine.OpenMusicTags();
                long duration = (_engine.Length+500)/1000;
                var song = await Task.Run(()=>reader.Read(item.Source,job.Token),job.Token);
                job.Token.ThrowIfCancellationRequested();
                if (!await TimedLyrics.Fetch(TimedLyrics.Client,song,duration,path,job.Token))
                {
                    if (manual && !job.IsCancellationRequested) Notice("No timed match. Check the title and artist or open a local LRC file.");
                    return;
                }
            }
            if (job.IsCancellationRequested || _prefs.PrivateMode || Current!=item) return;
            if (_musicView!=null) LoadLyrics(path);
            else if (manual) ShowMusicView();
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            System.Net.Http.HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            if (manual && !job.IsCancellationRequested) Notice("Lyrics unavailable. Check your connection or open a local LRC file.");
        }
        finally { if (_lyricsJob==job) _lyricsJob=null; }
    }
}
