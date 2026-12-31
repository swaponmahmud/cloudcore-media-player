using System.IO;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private sealed class ClipReports(Action<int>? signal = null) : IProgress<int>
    {
        internal List<int> Values { get; } = [];
        public void Report(int value)
        {
            Values.Add(value);
            signal?.Invoke(value);
        }
    }

    private static void TestClips(string dir)
    {
        string input = Path.Combine(dir, "sample.avi");
        var movie = new MediaItem(input, "Generated video");
        bool Editable(MediaItem item, PlaybackState state, bool seekable = true) =>
            ClipMarks.CanEdit(item, state, true, seekable, 6000);
        Check(Editable(movie, PlaybackState.Playing) && Editable(movie, PlaybackState.Paused) &&
            !Editable(movie, PlaybackState.Playing, false) &&
            !Editable(new MediaItem("https://example.invalid/network.mp4", "Stream"), PlaybackState.Playing) &&
            !Editable(new MediaItem(Path.Combine(dir, "sample.wav"), "Song"), PlaybackState.Paused),
            "Clip cutting accepts playing and paused local videos, rejecting streams and music");
        var marks = new ClipMarks().Mark(true, 1200, 6000).Mark(false, 3200, 6000);
        var clip = marks.Job(input, 6000, "mp4");
        Check(clip.Start == 1.2m && clip.End == 3.2m && clip.Source == input &&
            ClipMarks.Parse(ClipMarks.Stamp(90001123)) == 90001123 &&
            marks.Mark(true, 4000, 6000).Out == null && new ClipMarks().Mark(false, 6000, 6000).In == 0,
            "Clip markers preserve milliseconds, reset an invalid end and capture an immutable export range");
        foreach (ClipMarks bad in new ClipMarks[] { new(), new(1500), new(500, 500), new(2000, 500), new(0, 6001) })
        {
            try { bad.Job(input, 6000, "mp4"); throw new InvalidOperationException("Invalid clip range accepted"); }
            catch (InvalidDataException) { }
        }
        string work = Directory.CreateDirectory(Path.Combine(dir, "Clip export")).FullName;
        string log = Path.Combine(work, "timing.txt");
        File.WriteAllText(log, "out_time_us=N/A\nout_time_us=1020000\nprogress=continue\n");
        Check(QuickClip.Percent(log, 2m) == 51, "FFmpeg progress uses elapsed encoded time");
        string? tool = Environment.GetEnvironmentVariable("CC_PLAYER_FFMPEG");
        if (string.IsNullOrWhiteSpace(tool))
        {
            Console.WriteLine("SKIP live clip export (set CC_PLAYER_FFMPEG to a local FFmpeg build)");
            return;
        }
        if (!Path.GetFileName(tool).Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
        {
            string binary = Path.Combine(work, "ffmpeg.exe");
            File.Copy(tool, binary);
            tool = binary;
        }
        Task.Run(async () =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var token = timeout.Token;
            var progress = new ClipReports();
            string output = Path.Combine(work, "movie & clip.mp4");
            string saved = await QuickClip.ExportAsync(clip, output, tool, progress, token);
            Check(saved == output && new FileInfo(saved).Length > 512 && progress.Values[0] == 0 &&
                progress.Values[^1] == 100 && progress.Values.SequenceEqual(progress.Values.Order()),
                "Live clip export writes a fresh file with monotonic progress");
            await CaptionServices.RunAsync(tool, work, token, "Could not check clip video and audio.",
                "-hide_banner", "-nostdin", "-loglevel", "error", "-n", "-protocol_whitelist", "file", "-i", saved,
                "-map", "0:v:0", "-vf", "crop=320:2:0:90", "-pix_fmt", "gray", "-f", "rawvideo", "frames.raw",
                "-map", "0:a:0", "-ac", "1", "-ar", "16000", "-f", "s16le", "sound.raw");
            var pixels = await File.ReadAllBytesAsync(Path.Combine(work, "frames.raw"), token);
            // MediaSamples moves a bright bar across the picture at 10 fps. Check both boundary frames.
            int Bar(int frame) => Array.FindIndex(pixels, frame * 640, 320, b => b > 130) - frame * 640;
            Check(pixels.Length == 20 * 640 && Math.Abs(Bar(0) - 60) <= 2 && Math.Abs(Bar(19) - 155) <= 2 &&
                Math.Abs(new FileInfo(Path.Combine(work, "sound.raw")).Length - 64000) <= 2048,
                "Export starts at frame 12, stops before frame 32 and retains two seconds of audio");
            try
            {
                await QuickClip.ExportAsync(clip, saved, tool, progress, token);
                throw new InvalidOperationException("Clip overwrote another file");
            }
            catch (InvalidDataException) { }
            using var cancel = new CancellationTokenSource();
            var cancelDuringVerification = new ClipReports(value => { if (value == 99) cancel.Cancel(); });
            try
            {
                await QuickClip.ExportAsync(clip, Path.Combine(work, "cancel.mp4"), tool, cancelDuringVerification, cancel.Token);
                throw new InvalidOperationException("Clip cancellation was ignored");
            }
            catch (OperationCanceledException) { }
            Check(!File.Exists(Path.Combine(work, "cancel.mp4")) && !Directory.EnumerateFiles(work, "cc-clip-*").Any(),
                "Clip export protects existing files and leaves no cancelled partial output");
        }).GetAwaiter().GetResult();
    }
}
