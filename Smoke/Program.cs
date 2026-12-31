using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        Console.WriteLine("PASS " + name);
    }

    static void WaitFor(Func<bool> ready, int timeout = 9000)
    {
        var timer = Stopwatch.StartNew();
        while (!ready())
        {
            if (timer.ElapsedMilliseconds > timeout) throw new TimeoutException("Playback did not reach the expected state.");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(25);
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        var dir = Directory.CreateTempSubdirectory("CCPlayer-").FullName;
        var app = new App { TestHost = true, ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var screen = new VideoSurface();
        var window = new Window { Content = screen, Width = 350, Height = 220, Left = -5000, Top = -5000,
            ShowActivated = false, ShowInTaskbar = false, Title = "CC Player playback test" };
        try
        {
            if (args is ["--verify-update-feed", var expectedVersion])
            {
                Task.Run(() => VerifyUpdateFeed(Version.Parse(expectedVersion))).GetAwaiter().GetResult();
                return 0;
            }
            if (args is ["--verify-update-file", var setup])
            {
                TestUpdateDialog(setup);
                return 0;
            }
            if (args is ["--verify-components"]) { VerifyComponents(dir); return 0; }
            if (args is ["--verify-500"]) { MediaSamples.Create(dir); TestFifth(dir); return 0; }
            if (args is ["--verify-400"]) { MediaSamples.Create(dir); TestControls400(dir); TestSound(dir); return 0; }
            if (args is ["--verify-seeking"])
            {
                MediaSamples.Create(dir);
                TestTimelineInput(dir);
                return 0;
            }
            LibraryTests.Run(dir);
            TestTvTools(dir);
            TestPreferences(dir);
            TestCollection(dir);
            TestComponents(dir);
            TestNetwork(dir);
            TestStudio(dir);
            TestSubtitles(dir);
            Console.WriteLine("PASS playlist and SQLite tests");
            Task.Run(() => TestUpdates(dir)).GetAwaiter().GetResult();
            MediaSamples.Create(dir);
            TestControls400(dir);
            TestSound(dir);
            TestFifth(dir);
            window.Show();
            WaitFor(() => screen.Handle != 0);
            using var player = new PlaybackEngine(screen.Handle, silentTest: true);
            TestTvRecording(player, dir);
            Check(player.Version.StartsWith("3.0.24"), "LibVLC " + player.Version);
            MediaItem Sample(string extension) => MediaFiles.Expand([Path.Combine(dir, "sample." + extension)]).Single();
            Check(player.Play(Sample("avi"), false), "start AVI");
            WaitFor(() => player.State == PlaybackState.Playing && player.HasVideo && player.Time > 250);
            Check(player.Resolution == "320 × 180" && player.Tracks(true).Any(t => t.Id >= 0 && t.Selected),
                "video dimensions and active audio track");
            Check(player.Pan(0,0,true) && player.Pan(1,1), "native 360 degree viewpoint commands");
            Check(player.Snapshot(Path.Combine(dir, "frame.png")), "request snapshot");
            WaitFor(() => File.Exists(Path.Combine(dir,"frame.png")) && new FileInfo(Path.Combine(dir,"frame.png")).Length > 100);
            Check(player.AddTrack(Path.Combine(dir, "sample.srt"), false), "attach SRT");
            WaitFor(() => player.Tracks(false).Any(t => t.Id >= 0));
            player.Pause(true);
            WaitFor(() => player.State == PlaybackState.Paused);
            Check(player.Seekable && player.Length >= 5000, "pause and duration");
            player.Seek(3000);
            player.Pause(false);
            WaitFor(() => player.Time >= 2800 && player.State == PlaybackState.Playing, 2000);
            Check(player.Delay(true, 100) && player.Delay(false, -100), "audio and subtitle timing");
            Check(player.Rate(1.5f), "speed");
            Check(player.Equalize([4,0,0,0,0,0,0,0,0,0], -3) && player.Equalize(null), "equalizer and preamp");
            player.Stop();
            Check(player.Play(Sample("wav")), "start WAV");
            WaitFor(() => player.State == PlaybackState.Playing && player.Time > 200);
            Check(!player.HasVideo && player.Tracks(true).Count > 0, "audio-only playback");
            var (rate, bitrate) = player.AudioInfo();
            // The fixture is PCM stereo, 16 bits at 48 kHz. VLC can omit a PCM bitrate.
            Check(rate == "48 kHz" && bitrate is "1536 Kbps" or "-- Kbps", $"WAV audio info ({rate}, {bitrate})");
            WaitFor(() => player.State == PlaybackState.Ended);
            Check(true, "end of media");
            TestNativeAudio(player, Sample("wav"), screen.Handle);
            foreach (var path in args)
            {
                var sample = MediaFiles.Expand([path]).Single();
                Check(player.Play(sample), "start " + sample.Kind);
                WaitFor(() => player.State == PlaybackState.Playing && player.Time >= 200 && (sample.IsAudio || player.HasVideo));
                Check(player.Tracks(true).Any(t => t.Id >= 0 && t.Selected), sample.Kind + " audio track");
                if (!sample.IsAudio) Check(player.Resolution.Length > 0, sample.Kind + " rendered video");
                player.Stop();
            }
            TestTimelineInput(dir);
            TestWindow(dir);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            window.Close();
            app.Shutdown();
            Directory.Delete(dir, true);
        }
    }

    private static void TestWindow(string dir)
    {
        var home = new MainWindow(true) { ShowInTaskbar = false, ShowActivated = false, Left = -5000, Top = -5000,
            WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            bool loaded = false;
            home.Loaded += (_, _) => loaded = true;
            home.Show();
            WaitFor(() => loaded);
            Check(home.Welcome.IsVisible && home.Surface.Handle != 0, "player window and native video surface");
            TestSkins(home, dir);
            TestToolsMenu(home);
            TestLook(home,dir);
            var menu=new System.Windows.Controls.ContextMenu();
            home.AddAudioTools(menu);
            var sound=menu.Items.OfType<System.Windows.Controls.MenuItem>().Single(i=>i.Header.ToString()=="Live sound effects");
            foreach(int choice in new[]{1,5})
                ((System.Windows.Controls.MenuItem)sound.Items[choice]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            Check(home.PlaybackFilters()=="spatializer:normvol","live spatializer and automatic normalization enabled together");
            TestWheelInput(home);
            home.Import([Path.Combine(dir, "sample.wav"), Path.Combine(dir, "sample.avi")], true);
            WaitFor(() => home.Timeline.IsEnabled && home.Timeline.Value > 0);
            Check(home.AudioCard.IsVisible && home.Playlist.IsVisible && home.Queue.Items.Count == 2, "music view and queue");
            TestAudioTools(home, dir);
            TestDeckPlayback(home);
            WaitFor(() => home.Queue.SelectedIndex == 1 && home.Surface.IsVisible);
            Check(home.SkinId == "classic" && MovieBarsVisible(home) && !home.MusicArt.IsVisible, "video skin selected automatically");
            var handle = home.Surface.Handle;
            foreach (var id in new[] { "dvd", "divx", "kmp", "wmp11", "wmp12", "gom", "real", "classic" })
            {
                home.PreviewSkins(new(id, "ultra"));
                home.UpdateLayout();
                Check(home.SkinId == id && MovieBarsVisible(home) && handle != 0 && home.Surface.Handle == handle &&
                    home.Surface.IsVisible, "video surface and controls preserved with " + id);
            }
            Check(home.NowTitle.Text == "sample" && !home.AudioCard.IsVisible, "automatic advance from audio to video");
            home.OpenLaunch(new PlayerLaunch(["sample.wav"], dir, false));
            WaitFor(() => home.Timeline.Value > 0 && home.MusicArt.IsVisible);
            Check(home.SkinId == "ultra" && home.Queue.Items.Count == 3 && home.Queue.SelectedIndex == 2 &&
                !home.Surface.IsVisible, "forwarding a song replaces video playback and preserves the queue");
            home.OpenLaunch(new PlayerLaunch(["missing.mp4"], dir, false));
            Check(home.Queue.Items.Count == 3 && home.Queue.SelectedIndex == 2 && home.MusicArt.IsVisible,
                "a stale file does not interrupt the playing song");
            home.OpenLaunch(new PlayerLaunch(["sample.avi"], dir, false));
            WaitFor(() => home.Surface.IsVisible && home.Timeline.Value > 0);
            Check(home.SkinId == "classic" && home.Surface.Handle == handle && home.Queue.Items.Count == 4 &&
                home.Queue.SelectedIndex == 3, "forwarded video uses the original video window and selected skin");
            TestVideoTools(home, dir);
            TestVideoInput(home);
        }
        finally { home.Close(); }
    }
}
