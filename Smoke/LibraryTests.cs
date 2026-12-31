using System.IO;
using System.Text;

namespace CloudCoreMediaPlayer;

public static class LibraryTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TestFileAssociations(string directory)
    {
        var audio = MediaFiles.AudioExtensions;
        var video = MediaFiles.VideoExtensions;
        var playlists = MediaFiles.PlaylistExtensions;
        var all = video.Concat(audio).Concat(playlists).ToArray();
        Check(all.Length == all.Distinct(StringComparer.OrdinalIgnoreCase).Count() &&
              all.All(ext => ext.Length >= 2 && ext[0] == '.' && ext.Skip(1).All(char.IsAsciiLetterOrDigit) &&
                             ext.ToLowerInvariant() == ext), "Duplicate or unsafe media extension.");
        Check(audio.Contains(".mp3") && video.Contains(".mp4") && video.Contains(".mkv") &&
              playlists.SequenceEqual(new[] { ".m3u", ".m3u8" }), "Missing core file associations.");
        string[] filter = MediaFiles.Filter.Split('|');
        static string Patterns(IEnumerable<string> formats) => string.Join(';', formats.Select(ext => "*" + ext));
        Check(filter.Length == 8 && filter[1] == Patterns(all) && filter[3] == Patterns(video) &&
              filter[5] == Patterns(audio) && filter[7] == Patterns(playlists),
            "Open dialog filters differ from the registered media formats.");

        var dir = Directory.CreateDirectory(Path.Combine(directory, "Open with (100%) & \u09A2\u09BE\u0995\u09BE")).FullName;
        string track = Path.Combine(dir, "Track #1 \u2013 caf\u00E9 \u266B.Mp3");
        File.WriteAllText(track, "");
        foreach (string extension in all)
        {
            string path = Path.Combine(dir, "A file's name " + extension.ToUpperInvariant());
            bool list = playlists.Contains(extension);
            File.WriteAllText(path, list ? "#EXTM3U\n" + Path.GetFileName(track) : "");
            var parsed = MediaFiles.Expand([$"\"{path}\"", track]);
            Check(parsed.Count == 2 && parsed[0].Source == (list ? track : path) &&
                  parsed[0].IsAudio == (list || audio.Contains(extension)) && parsed[1].Source == track &&
                  parsed[1].Title == Path.GetFileNameWithoutExtension(track),
                $"External arguments did not open the registered {extension} format in order.");
        }
        foreach (string extension in new[] { ".exe", ".bin", ".iso", ".dat", ".cmd", ".lnk", ".html", ".txt" })
        {
            var path = Path.Combine(dir, "fake.mp4" + extension);
            File.WriteAllText(path, "");
            Check(!all.Contains(extension) && MediaFiles.Expand([path]).Count == 0,
                $"Non-media extension {extension} should not be registered or opened.");
        }
    }

    public static void Run(string tempDirectory)
    {
        string dir = Directory.CreateDirectory(Path.Combine(tempDirectory, "library-" + Guid.NewGuid().ToString("N"))).FullName;
        TestFileAssociations(dir);
        string audio = Path.Combine(dir, "A singer's track.FLAC");
        string video = Path.Combine(dir, "B film.mkv");
        string list = Path.Combine(dir, "test.m3u8");
        const string stream = "https://example.invalid/channel/live.m3u8?token=private-token";
        File.WriteAllText(audio, "");
        File.WriteAllText(video, "");
        File.WriteAllText(Path.Combine(dir, "ignored.txt"), "");
        File.WriteAllText(list, "#EXTM3U\n#EXTINF:-1,Missing\nabsent.mp4\nA singer's track.FLAC\n" +
            "#EXTINF:-1 tvg-name=\"One, two\",Cinema, HD\n#EXTVLCOPT:ignored\n" + stream +
            "\n" + new Uri(video).AbsoluteUri + "\ntest.m3u8\n" +
            "file://example.invalid/fake.mp4\n" + @"\\example.invalid\fake.mp4", Encoding.UTF8);

        var folder = MediaFiles.Expand([dir]);
        Check(folder.Count == 2 && folder[0].Source == audio && folder[1].Source == video,
            "Folder import should return just the two tracks in order.");
        var items = MediaFiles.Expand([list]);
        Check(items.Count == 3, "Unsafe, missing and nested entries must be skipped.");
        Check(items[0] is { IsAudio: true, IsLocal: true, Kind: "FLAC", Title: "A singer's track" },
            "Relative audio path or discarded EXTINF title is incorrect.");
        Check(items[1] is { IsLocal: false, Kind: "LIVE", Title: "Cinema, HD", Source: stream },
            "IPTV title or signed URL was changed.");
        Check(items[2].Source == video && items[2].Kind == "MKV" && !items[2].IsAudio,
            "Local file URI should resolve to a video path.");
        Check(MediaFiles.TryStream(stream, out var channel) && channel.Title == "example.invalid",
            "URL title must hide private data.");
        Check(MediaFiles.TryStream("udp://@239.1.1.1:1234", out _) &&
              MediaFiles.TryStream("rtsp://example.invalid/live", out _) &&
              MediaFiles.TryStream("http://example.invalid/live.mp3?t=1", out var radio) && radio.IsAudio,
            "Expected IPTV, RTSP and radio stream support.");
        foreach (var invalid in new[] { audio, "file:///C:/example.mp4", "ftp://example.invalid/test",
                     "udp://239.1.1.1", "https://", "https://example.invalid/\nfile:///C:/test" })
            Check(!MediaFiles.TryStream(invalid, out _), "Unexpected stream accepted.");

        var exported = Path.Combine(dir, "saved.m3u8");
        MediaFiles.Save(exported, items);
        Check(MediaFiles.Expand([exported]).SequenceEqual(items), "Export round-trip failed.");
        MediaFiles.Save(exported, [new MediaItem(audio, "First\n" + stream)]);
        Check(MediaFiles.Expand([exported]).Count == 1, "A title injected an extra playlist entry.");
        foreach (var tag in new[] { "#EXT-X-TARGETDURATION:6", "#EXT-X-STREAM-INF:BANDWIDTH=1500000" })
        {
            File.WriteAllText(list, $"#EXTM3U\n{tag}\n{stream}\n{stream}");
            var hls = MediaFiles.Expand([list]);
            Check(hls.Count == 1 && hls[0].Source == list && hls[0].Kind == "LIVE",
                "HLS segments should never become separate queue items.");
            MediaFiles.Save(exported, hls);
            Check(MediaFiles.Expand([exported]).SequenceEqual(hls), "Local HLS playlist export changed the stream.");
            try
            {
                MediaFiles.Save(list, hls);
                throw new InvalidOperationException("Saving a queue over the source stream was allowed.");
            }
            catch (IOException) { }
        }

        string db = Path.Combine(dir, "history", "resume.db");
        using (var history = new PlaybackHistory(db))
        {
            history.SavePosition(stream, 900);
            history.SavePosition(list, 300);
            history.SavePosition(video, 1234);
            history.SavePosition(video, 5678);
            history.SavePosition(audio, 4200);
            Check(history.Position(stream) == 0 && history.Position(list) == 0,
                "Live streams must not be retained.");
        }
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(db)).Contains("private-token"),
            "Signed URL leaked into local history.");
        using (var history = new PlaybackHistory(db))
        {
            Check(history.Position(video) == 5678 && history.Position(audio) == 4200, "Resume persistence failed.");
            history.SavePosition(video, 0);
            Check(history.Position(video) == 0 && history.Position(audio) == 4200, "Resume reset failed.");
            history.Clear();
            Check(history.Position(audio) == 0, "History was not cleared.");
        }
    }
}
