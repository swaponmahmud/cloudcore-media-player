using System.IO;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestVideoTools(MainWindow home, string dir)
    {
        var item = new MediaItem(Path.Combine(dir, "sample.avi"), "sample");
        home.SkinCommand("pause");
        WaitFor(() => home.VideoEngine?.State == PlaybackState.Paused);
        var engine = home.VideoEngine!;
        var streams = engine.StreamInfo();
        var current = (MediaItem)home.Queue.SelectedItem;
        home.ApplyCaptions(current, [new Cue(0,2000,"English")], false);
        home.ApplyCaptions(current, [new Cue(1000,3500,"বাংলা")], true);
        Check(home.StyledText(0)=="English" && home.StyledText(1000)=="English\nবাংলা" &&
            home.StyledText(2000)=="বাংলা", "dual captions follow both time ranges over paused video");
        home.ResetSubtitles();
        Check(home.StyledText(1000)=="", "clear both styled tracks");
        Check(streams.Any(t => t.Kind == "Video" && t.Codec.Length > 0 && t.Format.Contains("320 × 180") &&
              t.Format.Contains("10 fps")) && streams.Any(t => t.Kind == "Audio" && t.Format.Contains("48 kHz")),
            "real AVI codec, dimensions, frame rate and audio format");
        var loop = new PlaybackLoop();
        loop.Begin(1250);
        Check(!loop.End(1200) && loop.End(2750) && loop.RestartAt(2700) == null && loop.RestartAt(2800) == 1250,
            "A–B repeat interval and ordering");
        loop.Clear();
        Check(loop.RestartAt(5500) == null, "clear A–B range");
        using (var saved = new VideoBookmarks(dir))
        {
            saved.Set(item.Source, 2250, true);
            saved.Set(item.Source, 500, true);
            saved.Set(item.Source, 500, true);
            saved.Set("https://example.invalid/private", 500, true);
            Check(saved.Read("https://example.invalid/private").Count == 0, "bookmarks exclude stream URLs");
        }
        using (var loaded = new VideoBookmarks(dir))
        {
            Check(loaded.Read(item.Source).SequenceEqual(new long[] { 500, 2250 }), "persistent sorted bookmarks");
            loaded.Set(item.Source, 500, false);
            Check(loaded.Read(item.Source).Single() == 2250, "remove a bookmark");
        }
        Check(!VideoPreview.Supports(new("https://example.invalid/film.mp4", "")) &&
              !VideoPreview.Supports(new(Path.Combine(dir, "local.m3u8"), "")), "no remote or playlist thumbnail probes");
        var preview = new VideoPreview();
        try
        {
            long position = engine.Time;
            BitmapSource? frame = preview.RenderAsync(item, 1400, CancellationToken.None).GetAwaiter().GetResult();
            Check(frame is { IsFrozen: true, PixelWidth: 192, PixelHeight: 108 } &&
                engine.Time == position && engine.State == PlaybackState.Paused, "real thumbnail preserves paused playback");
            // At 1.4s the sample's cyan stripe crosses x=49 in the scaled frame.
            var pixels = new byte[192 * 108 * 4];
            frame!.CopyPixels(pixels, 192 * 4, 0);
            Check(pixels[49 * 4 + 1] > 140 && pixels[5 * 4 + 1] < 90,
                "thumbnail contains the requested frame, not the first frame");
        }
        finally { preview.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        var before = (home.Width, home.Height, home.Topmost, home.Playlist.Visibility);
        home.TogglePictureInPicture();
        home.UpdateLayout();
        Check(home.Topmost && home.Width <= 420 && !home.Playlist.IsVisible &&
            !home.MovieHeader.IsVisible && home.Surface.IsVisible, "compact picture in picture");
        home.TogglePictureInPicture();
        home.UpdateLayout();
        Check(before == (home.Width, home.Height, home.Topmost, home.Playlist.Visibility), "restore from picture in picture");
        engine.Zoom(1.5f);
        engine.Zoom(0);
        engine.AdjustPicture(1.1f, .9f, 1.1f);
        engine.AdjustPicture(1, 1, 1);
        engine.StepFrame();
        WaitFor(() => engine.State == PlaybackState.Paused);
        foreach (int angle in new[] { 90, 0 })
        {
            home.RotateVideo(angle);
            WaitFor(() => home.VideoEngine is { HasVideo: true, State: PlaybackState.Paused }, 12000);
            Check(home.VideoRotation == angle && home.Surface.IsVisible, $"rotation {angle}° restores paused video");
        }
        home.SkinCommand("play");
        WaitFor(() => home.VideoEngine?.State == PlaybackState.Playing);
    }
}
