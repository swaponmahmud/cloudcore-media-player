using System.Buffers.Binary;
using System.IO;
using System.Globalization;

namespace CloudCoreMediaPlayer;

internal static partial class StudioRender
{
    // Limit scratch images to two seconds, irrespective of the selected running time.
    private const int Fps = 24, Batch = 2 * Fps;
    private static async Task UpscaleAsync(StudioJob job, string ffmpeg, string work, string temp, CancellationToken token)
    {
        string exe = CaptionServices.RequireFile(job.Upscaler,
            "Choose a trusted Real-ESRGAN NCNN Vulkan executable.", "realesrgan-ncnn-vulkan.exe");
        string models = Path.Combine(Path.GetDirectoryName(exe)!, "models");
        foreach (string extension in new[] { "bin", "param" })
            CaptionServices.RequireFile(Path.Combine(models, $"realesr-animevideov3-x2.{extension}"),
                "Place the realesr-animevideov3-x2 model files in the models folder beside Real-ESRGAN.");
        if (job.End is null)
            throw new InvalidDataException("Select an end time for the AI upscale range.");
        int frames = (int)Math.Round((job.End.Value - job.Start) * Fps);
        if (frames < 1) throw new InvalidDataException("Choose a longer video range.");
        string input = Directory.CreateDirectory(Path.Combine(work, "input")).FullName;
        string enhanced = Directory.CreateDirectory(Path.Combine(work, "enhanced")).FullName;
        string parts = Path.Combine(work, "parts.txt");
        int done = 0;
        while (done < frames)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(frames - done, Batch);
            var slice = job with { Start = job.Start + (decimal)done / Fps, End = null };
            var args = slice.Input();
            args.AddRange(["-map", "0:V:0", "-vf", "fps=24", "-frames:v", count.ToString(CultureInfo.InvariantCulture),
                "-pix_fmt", "rgb24", "-start_number", "1", "input/%04d.png"]);
            await CaptionServices.RunAsync(ffmpeg, work, token, "Could not decode video frames for upscaling.",
                [.. args]).ConfigureAwait(false);
            var originals = Directory.GetFiles(input, "*.png");
            if (originals.Length == 0) break;
            var (w, h) = PngSize(originals[0]);
            if (Math.Max(w, h) > 1920 || Math.Min(w, h) > 1080)
                throw new InvalidDataException("Choose video up to 1080p to produce a maximum of 4K.");
            if (new DriveInfo(Path.GetPathRoot(work)!).AvailableFreeSpace < (long)w * h * 16 * originals.Length + 128_000_000)
                throw new InvalidDataException("Free more space on the Windows temporary drive before upscaling.");

            await CaptionServices.RunAsync(exe, work, token, "Real-ESRGAN failed. Check Vulkan, GPU drivers and model files.",
                "-i", input, "-o", enhanced, "-n", "realesr-animevideov3", "-s", "2", "-m", models, "-f", "png")
                .ConfigureAwait(false);
            var results = Directory.GetFiles(enhanced, "*.png").Order(StringComparer.Ordinal).ToArray();
            if (results.Length != originals.Length || results.Any(p => PngSize(p) != (w * 2, h * 2)))
                throw new InvalidDataException("Real-ESRGAN did not return all frames at twice the resolution.");
            for (int i = 0; i < results.Length; i++)
                File.Move(results[i], Path.Combine(work, $"frame-{i:D4}.png"));

            string part = $"clip-{done:D8}.mp4";
            await CaptionServices.RunAsync(ffmpeg, work, token, "Could not encode upscaled frames. Check H.264 support.",
                "-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-framerate", "24", "-i", "frame-%04d.png",
                "-pix_fmt", "yuv420p", "-c:v", "libx264", "-crf", "18", "-preset", "fast", part).ConfigureAwait(false);
            await File.AppendAllTextAsync(parts, $"file '{part}'\n", token).ConfigureAwait(false);
            foreach (string p in originals) File.Delete(p);
            foreach (string p in Directory.GetFiles(work, "frame-*.png")) File.Delete(p);
            done += originals.Length;
            if (originals.Length < count) break;
        }
        if (done == 0) throw new InvalidDataException("The selected range contains no video.");
        await CaptionServices.RunAsync(ffmpeg, work, token, "Could not mux the upscaled video with its audio.",
            "-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-f", "concat", "-safe", "1",
            "-protocol_whitelist", "file", "-i", parts, "-ss", StudioJob.Seconds(job.Start),
            "-protocol_whitelist", "file", "-i", job.Source, "-map", "0:v:0", "-map", "1:a:0?",
            "-map_metadata", "-1", "-map_chapters", "-1", "-t", StudioJob.Seconds((decimal)done / Fps),
            "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", temp).ConfigureAwait(false);
    }

    private static (int Width, int Height) PngSize(string path)
    {
        Span<byte> header = stackalloc byte[24];
        using var file = File.OpenRead(path);
        file.ReadExactly(header);
        return (BinaryPrimitives.ReadInt32BigEndian(header[16..]), BinaryPrimitives.ReadInt32BigEndian(header[20..]));
    }
}
