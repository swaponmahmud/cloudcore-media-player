using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestTimelineInput(string dir)
    {
        var home = new MainWindow(true) { ShowInTaskbar = false, ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        try
        {
            home.Show();
            home.PreviewSkins(new("modern", "modern"));
            var slider = home.Timeline;
            var player = home.VideoEngine!;
            void Open(string filename)
            {
                home.Import([Path.Combine(dir, filename)], true);
                WaitFor(() => slider.IsEnabled && slider.Maximum > 3000 && player.State == PlaybackState.Playing);
                home.UpdateLayout();
            }

            // Route through the actual WPF Slider. Its class handler marks a track press
            // handled before the player's instance handler. Supply the chosen track value
            // without moving the user's pointer or depending on desktop coordinates.
            bool RaiseButton(RoutedEvent routed)
            {
                var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = routed };
                slider.RaiseEvent(args);
                return args.Handled;
            }
            void Click(double fraction, string test, bool drag = false)
            {
                long expected = (long)(slider.Maximum * fraction);
                var before = player.State;
                Check(RaiseButton(UIElement.PreviewMouseLeftButtonDownEvent), "Slider consumes track press");
                if (drag) slider.Value = slider.Maximum * .35;
                slider.Value = expected;
                RaiseButton(UIElement.PreviewMouseLeftButtonUpEvent);
                try { WaitFor(() => Math.Abs(player.Time - expected) < 550 && player.State == before, 1600); }
                catch (TimeoutException) { throw new InvalidOperationException($"{test} expected {expected} ms, got {player.Time} ms ({player.State})."); }
                Check(!slider.IsMouseCaptureWithin, test);
            }

            Open("sample.avi");
            Click(.65, "modern timeline click advances playing video");
            home.SkinCommand("pause");
            WaitFor(() => player.State == PlaybackState.Paused);
            // Native capture can route a mouse event without a dispatcher context.
            // Force cancellation of several outstanding thumbnail requests in that state.
            var previousContext = SynchronizationContext.Current;
            try
            {
                SynchronizationContext.SetSynchronizationContext(null);
                for (int i = 0; i < 6; i++)
                {
                    slider.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                        { RoutedEvent = Mouse.PreviewMouseMoveEvent });
                    slider.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                        { RoutedEvent = Mouse.MouseLeaveEvent });
                }
            }
            finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
            long cancelledAt = Environment.TickCount64;
            WaitFor(() => Environment.TickCount64 - cancelledAt > 220);
            Check(player.State == PlaybackState.Paused && player.Time > player.Length * .45,
                "rapid thumbnail cancellation leaves playback untouched");
            Click(.15, "timeline click rewinds video while staying paused");
            Click(.70, "timeline drag commits the last position", true);
            RaiseButton(UIElement.PreviewMouseLeftButtonDownEvent);
            slider.Value = slider.Maximum * .10;
            slider.ReleaseMouseCapture();
            slider.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent });
            RaiseButton(UIElement.PreviewMouseLeftButtonUpEvent);
            WaitFor(() => Math.Abs(slider.Value - player.Time) < 200, 1600);
            Check(player.Time > player.Length * .55, "losing capture cancels an unfinished drag");

            home.PreviewSkins(new("classic", "winamp"));
            home.UpdateLayout();
            home.SkinCommand("seek", .25);
            WaitFor(() => Math.Abs(player.Time - player.Length * .25) < 550, 1600);
            Check(player.State == PlaybackState.Paused, "classic video seek keeps pause");
            home.PreviewSkins(new("modern","modern"));
            Open("sample.wav");
            Click(.60, "modern timeline click advances local audio");
            home.SkinCommand("pause");
            WaitFor(() => player.State == PlaybackState.Paused);
            home.PreviewSkins(new("modern", "winamp"));
            home.UpdateLayout();
            var deck = (WinampDeck)home.MusicArt.Child;
            var bar = deck.Children.OfType<Slider>().Single(control => Equals(control.Tag, "seek"));
            bar.Value = .20;
            WaitFor(() => Math.Abs(player.Time - player.Length * .20) < 450, 1600);
            Check(player.State == PlaybackState.Paused, "Winamp audio slider rewinds the paused track");
            home.PreviewSkins(new("modern", "modern"));
            home.UpdateLayout();
            RaiseButton(UIElement.PreviewMouseLeftButtonDownEvent);
            home.SkinCommand("stop");
            RaiseButton(UIElement.PreviewMouseLeftButtonUpEvent);
            Check(!slider.IsEnabled && !slider.IsMouseCaptureWithin, "stopping resets the playback slider");
        }
        finally { home.Close(); }
    }
}
