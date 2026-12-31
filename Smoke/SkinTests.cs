using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    static void TestSkins(MainWindow home, string dir)
    {
        string path = Path.Combine(dir, "profile", "skins.json");
        var choices = new SkinPreferences("classic", "jukebox", true);
        choices.Save(path);
        Check(SkinPreferences.Load(path) == choices, "persist independent video and audio skins");
        var fromElsewhere = choices with { Video = "divx" };
        fromElsewhere.Save(path);
        var changedAudio = choices with { Audio = "winamp" };
        var merged = changedAudio.Commit(path, choices, false, true);
        Check(merged == new SkinPreferences("divx", "winamp", true), "save preserves concurrent changes to other media type");
        TestMediaClasses();
        string? settingsUri = null;
        bool opened = FileAssociations.OpenDefaults(info => { if (info.UseShellExecute) settingsUri = info.FileName; });
        Check(opened && settingsUri == "ms-settings:defaultapps", "manual settings button uses the Windows defaults URI");
        Check(!FileAssociations.OpenDefaults(_ => throw new InvalidOperationException()), "Windows Settings failure is reported");
        File.WriteAllText(path, "{unknown");
        Check(SkinPreferences.Load(path) == new SkinPreferences(), "invalid preferences fall back to CC Modern");
        Check(new SkinPreferences("ultra", "dvd").Resolve(false) == PlayerSkin.Modern, "video and audio preference validation");

        var dialog = new SettingsWindow(new(), home.PreviewSkins, false) { ShowInTaskbar = false,
            ShowActivated = false, Left = -5000, Top = -5000, WindowStartupLocation = WindowStartupLocation.Manual };
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            dialog.Show();
            WaitFor(() => dialog.IsLoaded);
            Render(dialog, "settings");
            Check(dialog.Videos.Children.Count == 12 && dialog.Music.Children.Count == 11, "skin chooser with all video and music options");
            foreach (var b in dialog.Videos.Children.OfType<Button>().Concat(dialog.Music.Children.OfType<Button>()))
            {
                Click(b);
                string key = (string)b.Tag;
                // Allow the new window dimensions to take effect before rendering.
                home.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                home.UpdateLayout();
                Check(home.SkinId == key && dialog.Selection.Resolve(null).Id == key, "select " + key);
                if (key is "modern" or "custom" or "gold")
                    Check(home.Header.IsVisible && home.Controls.IsVisible && !home.MusicArt.IsVisible &&
                        !home.MovieHeader.IsVisible && !home.MovieTransport.IsVisible, "restore modern controls");
                else if (key is "classic" or "dvd" or "divx" or "wmp10" or "wmp11" or "wmp12" or "real" or "gom" or "kmp")
                    Check(MovieBarsVisible(home) && !home.MusicArt.IsVisible && !home.Welcome.IsVisible,
                        key + " has its own title bar and transport");
                else CheckDeck(home, key);
                Render(home, key);
            }
            Click(dialog.FormatsTab);
            WaitFor(() => dialog.Types.Children.Count == 6);
            Render(dialog, "associations");
            Check(FileAssociations.IsOurs("CloudCoreMediaPlayer.Video") && FileAssociations.IsOurs(@"Applications\CloudCoreMediaPlayer.exe") &&
                !FileAssociations.IsOurs("OtherPlayer.Audio") && !FileAssociations.IsOurs("CloudCoreMediaPlayer.Audio.Bak"), "recognize only CC Player shell handlers");
            var actual = FileAssociations.CurrentDefaults();
            Check(actual.IsSubsetOf(MediaFiles.AudioExtensions.Concat(MediaFiles.VideoExtensions).Concat(MediaFiles.PlaylistExtensions)),
                "read current Windows defaults without changing them");
            dialog.ShowFormatsStatus(true, [".mp3", ".wav", ".mp4", ".m3u8"]);
            Check(dialog.Registration.Text.Contains("4 of 73") && ((TextBlock)dialog.Types.Children[0]).Text.Contains("2 / 32") &&
                ((WrapPanel)dialog.Types.Children[1]).Children.OfType<TextBlock>().Count(t => t.Text.StartsWith("\u2713")) == 2,
                "display a mix of selected and remaining formats");
            Check(dialog.FormatsPage.IsVisible && dialog.DefaultButton.IsVisible && dialog.Types.Children.Count == 6, "default apps page and format groups");
            Click(dialog.SkinsTab);
            Check(dialog.SkinsPage.IsVisible, "return to skin chooser");
        }
        finally { dialog.Close(); home.PreviewSkins(new()); }
        TestModalSkinSave(dir);
    }

    private static void TestModalSkinSave(string dir)
    {
        static MainWindow Open(string profilePath)
        {
            var window = new MainWindow(true, profilePath) { ShowInTaskbar = false, ShowActivated = false,
                Left = -5000, Top = -5000, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            WaitFor(() => window.IsLoaded);
            return window;
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static void Choose(Panel cards, string id) =>
            Click(cards.Children.OfType<Button>().Single(b => Equals(b.Tag, id)));
        static void Cancel(SettingsWindow picker)
        {
            // Invoke OnClick so WPF's IsCancel button runs its normal dialog command.
            ((IInvokeProvider)new ButtonAutomationPeer(picker.Dismiss)).Invoke();
            WaitFor(() => !picker.IsVisible, 1500);
        }
        static void Edit(MainWindow owner, Action<SettingsWindow> edit)
        {
            Exception? failure = null;
            bool completed = false;
            void ClosePicker()
            {
                foreach (var window in owner.OwnedWindows.OfType<SettingsWindow>().ToArray())
                    if (window.IsVisible) window.Close();
            }
            // ShowDialog spins a nested dispatcher. Always unwind it before surfacing a failure.
            var guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            guard.Tick += (_, _) =>
            {
                guard.Stop();
                failure ??= new TimeoutException("The Settings dialog did not close.");
                ClosePicker();
            };
            var operation = owner.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                try
                {
                    var picker = owner.OwnedWindows.OfType<SettingsWindow>().Single(w => w.IsVisible);
                    edit(picker);
                    if (picker.IsVisible) throw new InvalidOperationException("Settings remained open after Save or Cancel.");
                    completed = true;
                }
                catch (Exception ex) { failure = ex; }
                finally { ClosePicker(); }
            }));
            guard.Start();
            try { Click(owner.SettingsButton); }
            finally { guard.Stop(); operation.Abort(); ClosePicker(); }
            if (failure != null) throw new InvalidOperationException("Settings interaction failed.", failure);
            if (!completed) throw new InvalidOperationException("Settings did not open modally.");
        }

        string profile = Path.Combine(dir, "modal-profile", "skins.json");
        var saved = new SkinPreferences("classic", "winamp", true);
        var first = Open(profile);
        try
        {
            var second = Open(profile);
            try
            {
                Check(second.SkinId == "modern", "fresh isolated skin profile");
                Edit(first, picker =>
                {
                    Choose(picker.Videos, "classic");
                    Choose(picker.Music, "winamp");
                    Check(picker.Selection == saved && !File.Exists(profile), "preview does not write settings");
                    Click(picker.SaveButton);
                });
                Check(first.SkinId == "winamp" && SkinPreferences.Load(profile) == saved, "Save persists both skin choices and the idle view");
                WaitFor(() => second.SkinId == "winamp", 1800);
                Check(second.MusicArt.Child is WinampDeck, "an already open window follows saved skin changes");
            }
            finally { second.Close(); }
        }
        finally { first.Close(); }

        var restarted = Open(profile);
        try
        {
            Check(restarted.SkinId == "winamp", "restart restores the saved idle skin");
            Edit(restarted, picker =>
            {
                Check(picker.Selection == saved, "restart restores audio and video choices");
                Choose(picker.Music, "ultra");
                Choose(picker.Videos, "dvd");
                Check(restarted.SkinId == "ultra" && picker.AudioHomeButton.IsChecked == true,
                    "video selection does not replace the audio preview for the empty window");
                ((ISelectionItemProvider)new RadioButtonAutomationPeer(picker.VideoHomeButton)).Select();
                Check(restarted.SkinId == "dvd", "explicit video preview before Cancel");
                Cancel(picker);
            });
            Check(restarted.SkinId == "winamp" && SkinPreferences.Load(profile) == saved, "Cancel rolls back the preview and leaves the profile unchanged");
        }
        finally { restarted.Close(); }

        // Reproduce the 1.2.2 profile left after selecting PowerMP3 before WMP 9.
        string legacy = Path.Combine(dir, "legacy.json");
        const string previous = """{"Video":"classic","Audio":"ultra","AudioHome":false}""";
        File.WriteAllText(legacy, previous);
        var upgraded = Open(legacy);
        try
        {
            Check(upgraded.SkinId == "ultra" && upgraded.MusicArt.Child is PowerDeck && upgraded.MusicArt.IsVisible &&
                File.ReadAllText(legacy) == previous, "old profile starts in PowerMP3 without writing on load");
            Edit(upgraded, picker =>
            {
                ((ISelectionItemProvider)new RadioButtonAutomationPeer(picker.VideoHomeButton)).Select();
                Check(upgraded.SkinId == "classic" && picker.VideoHomeButton.IsChecked == true,
                    "choose video when empty without changing either saved skin");
                Click(picker.SaveButton);
            });
        }
        finally { upgraded.Close(); }
        var again = Open(legacy);
        try
        {
            Check(again.SkinId == "classic" && MovieBarsVisible(again), "explicit video home survives restart with custom audio");
            Edit(again, picker =>
            {
                Choose(picker.Music, "ultra");
                Choose(picker.Videos, "classic");
                Check(picker.AudioHomeButton.IsChecked == true && picker.Summary.Text == "PowerMP3",
                    "selecting audio then video still shows audio on save");
                Render(picker, "settings-idle");
                Click(picker.SaveButton);
            });
            again.UpdateLayout();
            CheckDeck(again, "ultra");
            Check(SkinPreferences.Load(legacy) == new SkinPreferences("classic", "ultra", true),
                "reverse-order Save keeps PowerMP3 in the empty player");
            Check(again.Status.Text.Contains("PowerMP3"), "Save confirms the visible skin by name");
            Render(again, "idle-saved");
        }
        finally { again.Close(); }
        var replay = Open(legacy);
        try
        {
            Check(replay.SkinId == "ultra" && replay.MusicArt.IsVisible, "saved PowerMP3 starts with no media");
            replay.Import([Path.Combine(dir, "sample.avi")], true);
            WaitFor(() => replay.Surface.IsVisible && replay.Timeline.Value > 0);
            Check(replay.SkinId == "classic" && MovieBarsVisible(replay), "actual video opens in WMP Classic");
            replay.SkinCommand("stop");
            replay.UpdateLayout();
            Check(replay.SkinId == "ultra" && replay.MusicArt.IsVisible && !replay.Surface.IsVisible,
                "stopping a video restores PowerMP3 with no media");
            replay.Import([Path.Combine(dir, "sample.wav")], true);
            WaitFor(() => replay.Timeline.IsEnabled && replay.Timeline.Value > 0);
            replay.SkinCommand("pause");
            WaitFor(() => replay.PlayGlyph.Margin.Left == 3);
            Edit(replay, picker =>
            {
                Choose(picker.Music, "jukebox");
                Choose(picker.Videos, "dvd");
                Click(picker.SaveButton);
            });
            replay.UpdateLayout();
            Check(replay.SkinId == "jukebox" && replay.MusicArt.IsVisible && replay.Timeline.Value > 0,
                "modal Save updates paused music without interrupting playback");
            replay.SkinCommand("stop");
            Check(replay.SkinId == "jukebox" && replay.MusicArt.IsVisible, "stopping music keeps its saved idle skin");
        }
        finally { replay.Close(); }

        // Block a fresh temporary profile directory with a file, even when running as admin.
        string blocker = Path.Combine(dir, "blocked-modal-profile");
        string retryProfile = Path.Combine(blocker, "skins.json");
        File.WriteAllText(blocker, "test fixture");
        var retry = Open(retryProfile);
        try
        {
            Edit(retry, picker =>
            {
                Choose(picker.Videos, "classic");
                Choose(picker.Music, "winamp");
                Click(picker.SaveButton);
                Check(picker.IsVisible && picker.SaveError.IsVisible && picker.Selection == saved && !File.Exists(retryProfile),
                    "failed Save leaves Settings open with an error and both selections intact");
                File.Move(blocker, blocker + ".fixture");
                Directory.CreateDirectory(blocker);
                Click(picker.SaveButton);
            });
            Check(retry.SkinId == "winamp" && SkinPreferences.Load(retryProfile) == saved, "retry saves the same selection after the profile becomes writable");
        }
        finally { retry.Close(); }
    }

    private static bool MovieBarsVisible(MainWindow home) =>
        home.MovieHeader is { IsVisible: true, Child: not null } &&
        home.MovieTransport is { IsVisible: true, Child: not null } &&
        !home.Header.IsVisible && !home.Controls.IsVisible;

    private static void CheckDeck(MainWindow home, string id)
    {
        var deck = home.MusicArt.Child as Canvas;
        bool correctType = id switch
        {
            "winamp" => deck is WinampDeck,
            "ultra" => deck is PowerDeck,
            "jukebox" => deck is JukeboxDeck,
            "jet" or "aimp" or "nokia" or "walkman" or "sony" => deck is FreshDeck fresh && fresh.SkinId==id,
            _ => false
        };
        Check(home.SkinId == id && correctType && deck is { IsVisible: true, IsHitTestVisible: true } &&
            (deck.ActualHeight > deck.ActualWidth) == (id is not ("jet" or "aimp" or "sony")) && !home.Header.IsVisible && !home.Controls.IsVisible &&
            !home.MovieHeader.IsVisible && !home.MovieTransport.IsVisible, id + " deck replaces the standard window controls");
        Check(deck!.Children.OfType<Button>().Count(b => b.IsVisible && b.IsHitTestVisible && b.ActualWidth > 0) >= 3,
            id + " has interactive controls");
    }

    private static void TestDeckPlayback(MainWindow home)
    {
        home.PreviewSkins(new("classic", "winamp"));
        Check(home.SkinId == "winamp" && home.MusicArt.IsVisible && home.Timeline.Value > 0, "change audio skin during playback");
        // Pause the short fixture before testing the faders and rendering other decks.
        home.SkinCommand("pause", 0);
        WaitFor(() => home.PlayGlyph.Margin.Left == 3);
        Check(home.Queue.SelectedIndex == 0 && home.Timeline.Value > 0, "pause from the deck");
        var winamp = (WinampDeck)home.MusicArt.Child;
        Slider Fader(string key) => winamp.Children.OfType<Slider>().Single(s => Equals(s.Tag, key));
        Check(Enumerable.Range(0, 10).All(i => Fader("band" + i).Orientation == Orientation.Vertical),
            "ten individual Winamp equalizer bands");
        Fader("volume").Value = .40;
        WaitFor(() => Math.Abs(home.Volume.Value - 40) < .01);
        home.SkinCommand("volume", .75);
        WaitFor(() => Math.Abs(Fader("volume").Value - .75) < .001);
        Check(Math.Abs(home.Volume.Value - 75) < .01, "both directions of Winamp volume control");
        home.SkinCommand("band0", 4);
        home.SkinCommand("preamp", -3);
        WaitFor(() => Fader("band0").Value == 4 && Fader("preamp").Value == -3);
        var reset = winamp.Children.OfType<Button>().First(b => Equals(b.Tag, "eqreset"));
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(() => Fader("band0").Value == 0 && Fader("preamp").Value == 0);
        Check(true, "Winamp gain, preamp and reset");
        foreach (var id in new[] { "winamp", "ultra", "jukebox", "jet", "aimp", "nokia", "walkman", "sony" })
        {
            home.PreviewSkins(new("classic", id));
            home.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            home.UpdateLayout();
            CheckDeck(home, id);
            Check(home.PlayGlyph.Margin.Left == 3 && home.Queue.SelectedIndex == 0 && home.Timeline.Value > 0,
                id + " preserves the paused track");
            Render(home, id + "-paused");
        }
        home.SkinCommand("play", 0);
        WaitFor(() => home.PlayGlyph.Margin.Left == 0);
        double target = home.Timeline.Maximum * .60;
        home.SkinCommand("seek", .60);
        WaitFor(() => home.Timeline.Value >= target - 150 && home.Queue.SelectedIndex == 0, 1800);
        Check(home.Timeline.IsEnabled, "resume and seek from the audio deck");
    }

    static void Render(Window window, string name)
    {
        window.UpdateLayout();
        var view = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(view);
        var folder = Environment.GetEnvironmentVariable("CC_PLAYER_PREVIEWS");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(file);
    }
}
