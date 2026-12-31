using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestNativeAudio(PlaybackEngine player, MediaItem sample, nint window)
    {
        using var tags = player.OpenMusicTags();
        var song = tags.Read(sample.Source, CancellationToken.None);
        Check(song.Path == sample.Source && song.Title.Length != 0 && song.Album.Length != 0 &&
            song.Artist.Length != 0 && song.Genre.Length != 0, "VLC library metadata and fallback labels");
        using var queued = player.OpenMusic(sample, window) ?? throw new InvalidOperationException("Song preload failed");
        WaitFor(() =>
        {
            if (queued.State == PlaybackState.Paused) queued.Pause(false);
            return queued.State == PlaybackState.Playing && queued.Time > 0;
        });
        Check(!queued.HasVideo && queued.Length > 0, "Independent preloaded audio can resume");
        using var spectrum = new MusicSpectrum(player, sample, window);
        WaitFor(() => spectrum.Frames > 0);
        Check(spectrum.Levels(true).All(level => level is >= 0 and <= 1), "VLC delivers PCM to the visualizer");
    }

    private static void TestAudioTools(MainWindow home, string dir)
    {
        var menu = new ContextMenu();
        home.AddAudioTools(menu);
        var boost = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, MainWindow.T("Allow volume up to 200%")));
        double previous = home.Volume.Value;
        boost.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Wheel(home.Stage, 4800);
        Check(home.Volume.Maximum == 200 && home.Volume.Value == 200 && home.VolumeLabel.Text == "200%",
            "Volume boost also raises the wheel limit");
        boost.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(home.Volume.Maximum == 100 && home.Volume.Value == 100, "Disable boost and clamp the current gain");
        home.Volume.Value = previous;
        home.Status.Visibility = Visibility.Collapsed;

        string lyricPath = Path.Combine(dir, "lyrics-test.lrc");
        File.WriteAllText(lyricPath, "[offset:+100]\n[00:01.10][00:02.100]One\n[00:01.500]Two");
        Lyric[] lines = Lyric.Read(lyricPath);
        Check(lines.Length == 3 && lines[1] == new Lyric(1400, "Two") && lines[2] == new Lyric(2000, "One") &&
            Lyric.At(lines, 999) == -1 && Lyric.At(lines, 1000) == 0 && Lyric.At(lines, 3000) == 2 &&
            Lyric.At(lines, 1700) == 1, "Synchronized LRC offsets, multiple timestamps and seeking");

        string profilePath = Path.Combine(dir, "audio-test.json");
        float[] bass = AudioProfile.Presets["Bass boost"];
        new AudioProfile(bass, -2, true, true, 4).Save(profilePath);
        Check(AudioProfile.Read(profilePath) is { Enabled: true, Preamp: -2, Boost: true, Transition: 4 } restored &&
            restored.Bands.SequenceEqual(bass), "Audio boost, preset and crossfade settings round-trip");
        new AudioProfile([9], 0, false, false, 120).Save(profilePath);
        Check(AudioProfile.Read(profilePath) == null, "Reject invalid audio profiles");

        short[] pcm = new short[1024];
        double[] levels = new double[22];
        MusicSpectrum.Measure(pcm, levels, true);
        Check(levels.All(a => a == 0), "Silent PCM yields an empty spectrum");
        pcm[512] = short.MaxValue;
        MusicSpectrum.Measure(pcm, levels, true);
        double peak = levels.Max();
        MusicSpectrum.Measure(pcm, levels, false);
        Check(peak is > 0 and <= 1 && levels.Max() < peak, "PCM spectrum responds to impulses and pause");
    }
}
