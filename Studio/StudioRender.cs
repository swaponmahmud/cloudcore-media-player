using System.Globalization;
using System.IO;

namespace CloudCoreMediaPlayer;

internal enum StudioMode { Video, Audio, Extract, Recover, Upscale }
internal enum StudioEffect { None, Karaoke, Normalize, Surround, Virtualizer, NoiseReduction, Voice }

internal sealed record StudioJob(StudioMode Mode, string Source, string Format, decimal Start = 0, decimal? End = null,
    StudioEffect Effect = StudioEffect.None, string Model = "", string Upscaler = "")
{
    internal static string[] Formats(StudioMode mode) => mode switch
    {
        StudioMode.Audio => ["mp3", "wav", "m4a", "flac", "opus", "ogg"],
        StudioMode.Video => ["mp4", "mkv", "mov", "webm", "avi"],
        StudioMode.Extract => ["mp3"],
        StudioMode.Recover => ["mkv", "mp4"],
        StudioMode.Upscale => ["mp4"],
        _ => throw new InvalidDataException("Unknown export mode.")
    };

    internal static decimal ParseTime(string value)
    {
        var fields = value.Trim().Split(':');
        if (fields.Length is >= 1 and <= 3 &&
            decimal.TryParse(fields[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
            && (fields.Length == 1 || seconds < 60))
        {
            decimal total = 0;
            for (int i = 0; i < fields.Length - 1; i++)
            {
                if (!int.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ||
                    n > 999 || i > 0 && n > 59) throw InvalidTime();
                total = total * 60 + n;
            }
            if (seconds < 3600000) return decimal.Round(total * 60 + seconds, 3);
        }
        throw InvalidTime();
        static Exception InvalidTime() => new InvalidDataException("Use seconds or hours:minutes:seconds, such as 95.25 or 00:01:35.250.");
    }

    internal void Validate(string output)
    {
        if (!PlayerData.Local(Source) || !File.Exists(Source)) throw new InvalidDataException("Choose a local audio or video file.");
        if (!MediaFiles.IsLocalPath(output) || !Formats(Mode).Contains(Format) ||
            !Path.GetExtension(output).Equals("." + Format, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a local output path with the selected extension.");
        if (File.Exists(output) || Directory.Exists(output))
            throw new InvalidDataException("Choose a new name. Studio keeps the original and never overwrites an existing file.");
        if (Start < 0 || End <= Start) throw new InvalidDataException("End must be later than start.");
        if (Effect == StudioEffect.Surround && Format is "mp3" or "avi")
            throw new InvalidDataException("5.1 needs a multichannel format. Try FLAC, M4A, MKV or MP4.");
    }

    internal bool AudioOnly => Mode is StudioMode.Audio or StudioMode.Extract;
    internal bool NeuralAudio => Effect is StudioEffect.NoiseReduction or StudioEffect.Voice;
    internal static string Seconds(decimal n) => n.ToString("0.###", CultureInfo.InvariantCulture);
    internal string AudioFilter()
    {
        const string stereo = "aformat=channel_layouts=stereo,";
        const string loudness = "loudnorm=I=-16:LRA=11:TP=-1.5,aresample=48000";
        const string denoise = "aresample=48000,arnndn=m=voice.rnnn:mix=0.9";
        return Effect switch
        {
            StudioEffect.Karaoke => stereo + "stereotools=mlev=0.015625",
            StudioEffect.Normalize => loudness,
            StudioEffect.Surround => stereo + "surround=chl_in=stereo:chl_out=5.1",
            StudioEffect.Virtualizer => stereo + "stereowiden=delay=14,extrastereo=m=1.5,alimiter=limit=0.95",
            StudioEffect.NoiseReduction => denoise,
            StudioEffect.Voice => denoise + ",highpass=f=85,equalizer=f=3000:t=q:w=1:g=3," + loudness,
            _ => ""
        };
    }

    internal List<string> Input()
    {
        List<string> args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-n"];
        if (Mode == StudioMode.Recover)
            args.AddRange(["-fflags", "+genpts+discardcorrupt", "-err_detect", "ignore_err"]);
        if (Start > 0) args.AddRange(["-ss", Seconds(Start)]);
        // Bound the decoder as well as the muxer. Look-ahead filters must flush at the selected end.
        if (End.HasValue) args.AddRange(["-t", Seconds(End.Value - Start)]);
        args.AddRange(["-protocol_whitelist", "file", "-i", Source]);
        if (End.HasValue) args.AddRange(["-t", Seconds(End.Value - Start)]);
        return args;
    }

    internal string[] Arguments(string output)
    {
        var args = Input();
        args.AddRange(["-map_metadata", "-1", "-map_metadata:s", "-1", "-map_chapters", "-1", "-sn", "-dn"]);
        if (AudioOnly)
        {
            args.AddRange(["-map", "0:a:0", "-vn", "-c:a"]);
            args.Add(Format switch
            {
                "wav" => "pcm_s16le", "m4a" => "aac", "mp3" => "libmp3lame",
                "flac" => "flac", "ogg" => "libvorbis", "opus" => "libopus",
                _ => throw new InvalidDataException("Unsupported audio format.")
            });
            if (Format is "mp3" or "m4a" or "opus" or "ogg")
                args.AddRange(["-b:a", Effect == StudioEffect.Surround ? "384k" : "192k"]);
        }
        else
        {
            args.AddRange(["-map", "0:V:0", "-map", Effect == StudioEffect.None ? "0:a:0?" : "0:a:0"]);
            if (Mode == StudioMode.Recover && Format == "mkv")
                args.AddRange(["-c", "copy", "-avoid_negative_ts", "make_zero"]);
            else
            {
                args.AddRange(["-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-pix_fmt", "yuv420p"]);
                if (Format == "webm")
                    args.AddRange(["-c:v", "libvpx-vp9", "-crf", "30", "-b:v", "0", "-c:a", "libopus"]);
                else if (Format == "avi")
                    args.AddRange(["-c:v", "mpeg4", "-q:v", "4", "-c:a", "libmp3lame"]);
                else
                    args.AddRange(["-c:v", "libx264", "-preset", "fast", "-crf", "19", "-c:a", "aac"]);
                args.AddRange(["-b:a", Effect == StudioEffect.Surround ? "384k" : "192k"]);
            }
        }
        if (Effect != StudioEffect.None) args.AddRange(["-af", AudioFilter()]);
        if (Format is "mp4" or "mov" or "m4a") args.AddRange(["-movflags", "+faststart"]);
        args.Add(output);
        return [.. args];
    }
}

internal static partial class StudioRender
{
    internal static async Task<string> ExportAsync(StudioJob job, string output, string ffmpeg, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        job.Validate(output);
        string tool = CaptionServices.RequireFile(ffmpeg, "Select a trusted ffmpeg.exe under AI and services.", "ffmpeg.exe");
        string temp = Path.Combine(Path.GetDirectoryName(output)!, $"cc-{Guid.NewGuid():N}.{job.Format}");
        using var scratch = new StudioScratch();
        try
        {
            if (job.NeuralAudio)
            {
                string model = CaptionServices.RequireFile(job.Model, "Select an RNNoise model for noise reduction.");
                if (new FileInfo(model).Length > 64 * 1024 * 1024)
                    throw new InvalidDataException("Choose an RNNoise model smaller than 64 MiB.");
                File.Copy(model, Path.Combine(scratch.Path, "voice.rnnn"));
            }
            if (job.Mode == StudioMode.Upscale)
                await UpscaleAsync(job, tool, scratch.Path, temp, token).ConfigureAwait(false);
            else
                await CaptionServices.RunAsync(tool, scratch.Path, token,
                    "FFmpeg could not export. Check the input tracks, installed filters, codecs, model and free space.",
                    job.Arguments(temp)).ConfigureAwait(false);

            if (!File.Exists(temp) || new FileInfo(temp).Length < 32)
                throw new InvalidDataException("The selected range contains no usable media.");
            // Reject header-only outputs and files with no decodable video/audio, even after a successful remux.
            await CaptionServices.RunAsync(tool, scratch.Path, token,
                "The result has no decodable frames. Check your time range or try recovery as MP4.",
                "-nostdin", "-hide_banner", "-loglevel", "error", "-abort_on", "empty_output",
                "-protocol_whitelist", "file", "-i", temp, "-map", job.AudioOnly ? "0:a:0" : "0:V:0",
                job.AudioOnly ? "-frames:a" : "-frames:v", "1", "-f", "null", "-").ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temp, output, overwrite: false);
            return output;
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

internal sealed class StudioScratch : IDisposable
{
    internal string Path { get; } = Directory.CreateTempSubdirectory("CCPlayer-Studio-").FullName;
    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
