using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Runtime.InteropServices;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    // Raise WPF events directly. No OS input injection, focus change, or system volume changes.
    private static bool Wheel(UIElement target, int delta)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
            { RoutedEvent = Mouse.PreviewMouseWheelEvent };
        target.RaiseEvent(args);
        return args.Handled;
    }

    private static bool Enter(UIElement target, PresentationSource source, Key key = Key.Enter)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(args);
        return args.Handled;
    }

    private static void TestWheelInput(MainWindow home)
    {
        var source = PresentationSource.FromVisual(home)!;
        Check(!Enter(home.Stage, source), "Enter is left alone without a video");
        home.Volume.Value = 75;
        Check(Wheel(home.Stage, 45) && home.Volume.Value == 75 &&
            Wheel(home.MuteButton, 75) && home.Volume.Value == 80 && home.VolumeLabel.Text == "80%",
            "partial wheel deltas combine into one five-point volume change");
        Check(Wheel(home.Volume, -240) && home.Volume.Value == 70 && home.Status.Text.Contains("70%"),
            "two wheel notches lower volume and show the new value");
        home.SkinCommand("mute");
        Check(Wheel(home.PlayButton, 120) && home.VolumeLabel.Text == "75%", "wheel movement unmutes the player");
        Wheel(home.Stage, 1200);
        home.SkinCommand("mute");
        Check(Wheel(home.Stage, 120) && home.Volume.Value == 100 && home.VolumeLabel.Text == "100%",
            "wheel unmutes even at the upper bound");
        Check(Wheel(home.Stage, -2520) && home.Volume.Value == 0, "wheel clamps at zero");

        home.PreviewSkins(new("modern", "winamp", true));
        home.UpdateLayout();
        var deck = (WinampDeck)home.MusicArt.Child;
        var row = deck.Children.OfType<Button>().First(b => Equals(b.Tag, "select"));
        var dial = deck.Children.OfType<Slider>().Single(s => Equals(s.Tag, "volume"));
        Check(!Wheel(row, 120) && home.Volume.Value == 0, "Winamp playlist retains wheel scrolling");
        Check(Wheel(dial, 120) && home.Volume.Value == 5 && Math.Abs(dial.Value - .05) < .001,
            "wheel updates the Winamp volume display");
        home.PreviewSkins(new());
        home.Volume.Value = 75;
    }

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hwnd, out FullscreenDisplay.Bounds rect);

    private static void TestVideoInput(MainWindow home)
    {
        var source = PresentationSource.FromVisual(home)!;
        if (!home.Playlist.IsVisible) home.SkinCommand("list");
        home.UpdateLayout();
        double before = home.Volume.Value;
        Check(!Wheel(home.Queue, 120) && home.Volume.Value == before && !Enter(home.Queue, source),
            "the playlist retains scrolling and Enter for track selection");
        Check(Wheel(home.Surface, -120) && home.Volume.Value == before - 5,
            "wheel on the video surface adjusts player volume");
        var hwnd = new WindowInteropHelper(home).Handle;
        var monitor = FullscreenDisplay.MonitorBounds(hwnd);
        Check(monitor.Valid && hwnd != 0, "identify current monitor for the video player");
        // Keep the real HWND hidden before moving it into the monitor rectangle.
        home.Hide();
        var previous = (home.WindowState, home.Width, home.Height, home.ResizeMode);
        Check(FullscreenDisplay.GetWindowRect(hwnd, out var normal), "read normal window bounds");
        void CheckCoverage(string name)
        {
            home.UpdateLayout();
            FullscreenDisplay.GetWindowRect(hwnd, out var outer);
            GetClientRect(hwnd, out var content);
            Console.WriteLine($"Monitor {monitor.Width}x{monitor.Height}, window {outer.Left},{outer.Top} {outer.Width}x{outer.Height}, client {content.Width}x{content.Height}");
            Check(!home.IsVisible && home.WindowState == WindowState.Normal &&
                home.ResizeMode == ResizeMode.NoResize && !home.Topmost &&
                WindowChrome.GetWindowChrome(home) == null && home.Stage.Margin == new Thickness() &&
                home.Frame.Padding == new Thickness() && home.Frame.BorderThickness == new Thickness() &&
                home.Playlist.Visibility == Visibility.Collapsed && outer.Equals(monitor) &&
                content.Width == monitor.Width && content.Height == monitor.Height, name);
        }
        Check(Enter(home, source), "Enter activates video full screen");
        CheckCoverage("full-screen client covers the entire monitor including the taskbar area");
        Console.WriteLine("Explorer fullscreen API accepted: " + FullscreenDisplay.Mark(hwnd, true));
        home.SkinCommand("pause");
        WaitFor(() => home.PlayGlyph.Margin.Left == 3);
        Check(Enter(home, source) && !home.IsVisible &&
            previous == (home.WindowState, home.Width, home.Height, home.ResizeMode) &&
            FullscreenDisplay.GetWindowRect(hwnd, out var after) && after.Equals(normal) &&
            WindowChrome.GetWindowChrome(home) != null && home.Stage.Margin.Left == 6 &&
            home.Playlist.Visibility == Visibility.Visible, "Enter on paused video restores position, size, skin and playlist");
        foreach (var action in new[] { "maximize", "fullscreen", "F11", "F", "button", "double-click" })
        {
            if (action == "F11") Enter(home, source, Key.F11);
            else if (action == "F") Enter(home, source, Key.F);
            else if (action == "button") home.FullButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else if (action == "double-click")
            {
                var click = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
                // Set the WPF click count without moving or clicking the user's mouse.
                typeof(MouseButtonEventArgs).GetProperty(nameof(click.ClickCount))!.SetValue(click, 2);
                home.Stage.RaiseEvent(click);
            }
            else home.SkinCommand(action);
            CheckCoverage(action + " covers the taskbar area");
            Check(Enter(home, source, Key.Escape) && FullscreenDisplay.GetWindowRect(hwnd, out var bounds) &&
                bounds.Equals(normal) && !home.Topmost, "Escape restores previous bounds after " + action);
        }
        home.WindowState = WindowState.Maximized;
        home.SkinCommand("fullscreen");
        CheckCoverage("full screen from an already maximized player");
        home.SkinCommand("fullscreen");
        Check(home.WindowState == WindowState.Maximized && !home.Topmost && !home.IsVisible,
            "exit restores the previous maximized state");
        home.WindowState = WindowState.Normal;
        foreach (string id in new[] { "modern", "dvd", "divx", "classic" })
        {
            home.PreviewSkins(new(id, "ultra"));
            home.SkinCommand("fullscreen");
            CheckCoverage(id + " has no inset in full screen");
            home.SkinCommand("fullscreen");
        }
    }
}
