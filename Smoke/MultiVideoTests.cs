using System.IO;
using System.Windows;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestFourVideos(string dir)
    {
        var path = Path.Combine(dir, "sample.avi");
        var view = new MultiVideoWindow(true, false, "none", 50, false)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false, ShowInTaskbar = false, Left = -6000, Top = -6000
        };
        try
        {
            view.Show();
            WaitFor(() => view.IsLoaded);
            Check(view.OpenVideos([Path.Combine(dir, "sample.wav"), @"\\server\share\file.mp4", "https://example.org/video.mp4",
                Path.Combine(dir, "missing.mkv"), Path.Combine(dir, "sample.m3u")]) == 0 &&
                view.Panes.All(p => !p.Occupied), "four-video mode accepts local videos only");
            Check(view.OpenVideos(Enumerable.Repeat(path, 5), 2, paused: true) == 4 &&
                view.Speaker == 2 && view.Panes.Count(p => p.Audible) == 1,
                "four independent slots cap multi-file input and route one sound source");
            WaitFor(() => view.Panes.All(p => p.Engine is { HasVideo: true, State: PlaybackState.Paused }), 20000);
            Check(view.Panes.Select(p => p.Engine).Distinct().Count() == 4, "four actual local video decoders render concurrently");
            view.SelectAudio(1);
            Check(view.Panes[1].Audible && view.Panes.Count(p => p.Audible) == 1, "switch one active audio pane");
            view.SetAllPaused(false);
            WaitFor(() => view.Panes.All(p => p.Engine is { State: PlaybackState.Playing, Time: > 100 }));
            view.SetAllPaused(true);
            WaitFor(() => view.Panes.All(p => p.Engine?.State == PlaybackState.Paused));
            Check(true, "play and pause all four videos");
            var first = view.Panes[0];
            first.Seek(2200);
            first.SetPaused(false);
            WaitFor(() => first.Engine is { State: PlaybackState.Playing, Time: >= 2000 });
            Check(view.Panes.Skip(1).All(p => p.Engine?.State == PlaybackState.Paused),
                "independent seek and playback leave other panes paused");
            view.Clear(1);
            Check(view.Panes[1].Engine == null && !view.Panes[1].Occupied &&
                view.Speaker != 1 && view.Panes.Count(p => p.Audible) == 1,
                "clearing the audio pane releases its engine and chooses a remaining video");
            string bad = Path.Combine(dir, "invalid-four-video.avi");
            File.WriteAllBytes(bad, []);
            view.OpenVideos([bad], 1);
            WaitFor(() => view.Panes[1].Failed);
            Check(view.Panes[2].Engine?.State == PlaybackState.Paused, "one invalid video leaves the other players operational");
        }
        finally { view.Close(); }
        Check(view.Released, "closing the grid releases all native players and stops its timer");
    }
}
