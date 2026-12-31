using System.Globalization;
using System.IO;

namespace CloudCoreMediaPlayer;

internal sealed record ClipMarks(long? In = null, long? Out = null)
{
    internal static bool CanEdit(MediaItem? item, PlaybackState state, bool hasVideo, bool seekable, long length) =>
        item is { IsLocal: true } && !item.IsMusicOnly && PlayerData.Local(item.Source) &&
        state is PlaybackState.Playing or PlaybackState.Paused && hasVideo && seekable && length > 0;

    internal static string Stamp(long ms) => FormattableString.Invariant(
        $"{ms / 3600000:00}:{ms / 60000 % 60:00}:{ms / 1000 % 60:00}.{ms % 1000:000}");

    internal static long? Parse(string text) => string.IsNullOrWhiteSpace(text)
        ? null : checked((long)(StudioJob.ParseTime(text) * 1000));

    internal ClipMarks Mark(bool start, long position, long length)
    {
        if (position < 0 || position > length || start && position == length)
            throw new InvalidDataException("Set the start inside the video.");
        if (start) return new(position, Out > position ? Out : null);
        if (position <= (In ?? 0)) throw new InvalidDataException("Mark the end after the start.");
        return new(In ?? 0, position);
    }

    internal StudioJob Job(string source, long length, string format)
    {
        if (In is not long begin || Out is not long end)
            throw new InvalidDataException("Mark a start and an end for the clip.");
        if (begin < 0 || end <= begin || end > length)
            throw new InvalidDataException("The end must be after the start and within the video.");
        return new(StudioMode.Video, source, format, begin / 1000m, end / 1000m);
    }
}

internal static class QuickClip
{
    // FFmpeg writes key=value blocks. Read only the tail, even for a long export.
    internal static int Percent(string file, decimal duration)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Position = Math.Max(0, stream.Length - 8192);
            using var reader = new StreamReader(stream);
            int value = 0;
            while (reader.ReadLine() is { } line)
            {
                if (line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
                    long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out long us) && us > 0)
                    value = (int)Math.Min(98m, us / (duration * 10_000m));
            }
            return value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    internal static async Task<string> ExportAsync(StudioJob job, string output, string ffmpeg, IProgress<int> progress,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (job.Mode != StudioMode.Video || job.End == null || job.Effect != StudioEffect.None)
            throw new InvalidDataException("Choose a marked video range.");
        job.Validate(output);
        string tool = CaptionServices.RequireFile(ffmpeg, "Select ffmpeg.exe in Component Manager or AI and services.", "ffmpeg.exe");
        string temporary = Path.Combine(Path.GetDirectoryName(output)!, $"cc-clip-{Guid.NewGuid():N}.{job.Format}");
        using var scratch = new StudioScratch();
        string log = Path.Combine(scratch.Path, "progress.txt");
        try
        {
            var args = job.Arguments(temporary).ToList();
            // Limit the export encoder while the main player is still decoding.
            args.InsertRange(0, ["-nostats", "-stats_period", "0.25", "-progress", "progress.txt",
                "-abort_on", "empty_output_stream", "-threads:v", "2"]);
            args.InsertRange(args.Count - 1, ["-threads:v", "2"]);
            progress.Report(0);
            var render = CaptionServices.RunAsync(tool, scratch.Path, token,
                "FFmpeg could not cut this range. Check the source, format support and free space.", [.. args]);
            int shown = 0;
            while (!render.IsCompleted)
            {
                await Task.WhenAny(render, Task.Delay(250)).ConfigureAwait(false);
                int percent = Percent(log, job.End.Value - job.Start);
                if (percent > shown) progress.Report(shown = percent);
            }
            await render.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            progress.Report(99);
            await CaptionServices.RunAsync(tool, scratch.Path, token, "The clip has no decodable video. Choose a longer range.",
                "-nostdin", "-hide_banner", "-loglevel", "error", "-abort_on", "empty_output",
                "-protocol_whitelist", "file", "-i", temporary, "-map", "0:V:0", "-frames:v", "1", "-f", "null", "-")
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, output, overwrite: false);
            progress.Report(100);
            return output;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
