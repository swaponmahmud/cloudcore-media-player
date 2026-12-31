using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestTvTools(string dir)
    {
        Task.Run(TestCaptionServices).GetAwaiter().GetResult();
        var origin = TvFeed.WebAddress("https://tv.example.org/v1/list.m3u");
        var list = TvFeed.Channels("""
            #EXTM3U
            #EXTINF:-1 tvg-id="news" tvg-logo="logo.png" group-title="TV, News",News One
            live/index.m3u8?token=secret
            #EXTINF:-1 group-title="Music" tvg-logo="https://other.example.org/icon.png",Radio
            https://tv.example.org/radio
            file:///C:/Windows/win.ini
            \\server\share
            #EXTVLCOPT:sout=invalid
            https://tv.example.org/radio
            """u8.ToArray(), origin);
        Check(list.Count == 2 && list[0].Group == "TV, News" && list[0].Logo?.AbsoluteUri == "https://tv.example.org/v1/logo.png" &&
            list[0].Address == "https://tv.example.org/v1/live/index.m3u8?token=secret" && list[1].Logo == null,
            "TV channels keep names and groups, skip local paths, off-origin logos and duplicate URLs");
        Check(TvFeed.Channels("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=800000\nlive/hi.m3u8"u8.ToArray(), origin).Single().Address ==
            origin.AbsoluteUri, "TV import treats HLS as one channel");
        var json = TvFeed.Channels("""{"channels":[{"id":12,"title":"Cartoons","category":"Kids","stream_url":"/kids.m3u8"}]}"""u8.ToArray(), origin);
        Check(json.Single() is { Name: "Cartoons", Id: "12", Group: "Kids", Address: "https://tv.example.org/kids.m3u8" },
            "Web TV JSON endpoint supports relative streams");
        var guide = TvGuide.Parse("""
            <?xml version="1.0" encoding="utf-8"?>
            <tv><channel id="news"><display-name>News One</display-name></channel>
            <programme channel="news" start="20260711090000 +0600" stop="20260711100000 +0600"><title>Next</title></programme>
            <programme channel="news" start="20260711080000 +0600" stop="20260711090000 +0600"><title>Now</title></programme>
            </tv>
            """u8.ToArray());
        var now = new DateTimeOffset(2026, 7, 11, 2, 30, 0, TimeSpan.Zero);
        Check(guide.Schedule(list[0], now).Select(show => show.Title).SequenceEqual(["Now", "Next"]) &&
            guide.Schedule(list[0] with { Id = "other" }, now.AddHours(1)).Single().Title == "Next", "XMLTV time zones, sort and match");
        var library = new TvLibrary { Guide = guide };
        library.LoadFavourites(dir);
        library.SetChannels(list);
        Check(library.Toggle(list[0]) && !File.ReadAllText(Path.Combine(dir, "tv-favourites.txt")).Contains("secret"),
            "store TV favourites without saving signed links");
        var restored = new TvLibrary();
        restored.LoadFavourites(dir);
        restored.SetChannels(list);
        restored.OnlyFavourites = true;
        Check(restored.Visible().Single() == list[0], "favourites persist on channel reload");
        var window = new TvWindow(library, list[0], () => { })
        {
            ShowInTaskbar = false, ShowActivated = false, Left = -5000, Top = -5000,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            Check(window.Stations.Items.Count == 2 && window.Play.IsEnabled && !window.Logos.IsChecked.GetValueOrDefault(),
                "TV browser renders channel list with network images off by default");
        }
        finally { window.Close(); }
    }

    private sealed class TranslationFixture : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public bool Invalid { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var data = json.RootElement;
            if (request.Method != HttpMethod.Post || data.GetProperty("target").GetString() != "bn" ||
                data.GetProperty("api_key").GetString() != "test" || request.RequestUri!.Query != "")
                throw new Exception("Unexpected caption request");
            Requests++;
            var rows = data.GetProperty("q").EnumerateArray().Select(row => "bn-" + row.GetString()).ToArray();
            var body = JsonSerializer.Serialize(new { translatedText = Invalid ? Array.Empty<string>() : rows });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }
    }

    private static async Task TestCaptionServices()
    {
        foreach (string invalid in new[] { "http://remote.example.org/translate", "file:///C:/local", "http://localhost.example.org",
            "https://user:secret@example.org/translate", "https://example.org/translate?api_key=secret" })
        {
            try { CaptionServices.Endpoint(invalid); throw new Exception("Unsafe translation endpoint accepted."); }
            catch (InvalidDataException ex) { Check(!ex.Message.Contains("secret"), "reject unsafe caption endpoint without echoing secrets"); }
        }
        var url = CaptionServices.Endpoint("http://127.0.0.1:5000/translate");
        var handler = new TranslationFixture();
        using var client = new HttpClient(handler);
        var cues = Enumerable.Range(0, 55).Select(i => i == 16 ? "" : "line" + i).ToArray();
        var translated = await CaptionServices.TranslateBatches(cues, url, "test", CancellationToken.None, client);
        Check(handler.Requests == 3 && translated.SequenceEqual(cues.Select(line => line == "" ? "" : "bn-" + line)),
            "offline caption batches preserve order and blank cues");
        handler.Invalid = true;
        try
        {
            await CaptionServices.TranslateBatches(cues, url, "test", CancellationToken.None, client);
            throw new Exception("Mismatched translation lengths accepted.");
        }
        catch (InvalidDataException) { Check(true, "reject missing translated cues"); }
        try
        {
            await CaptionServices.TranscribeAsync("https://invalid.example.org/remote.mp4", new PlayerData(), CancellationToken.None);
            throw new Exception("Remote transcription input accepted.");
        }
        catch (InvalidDataException) { Check(true, "transcription requires a local media file"); }
        try
        {
            await CaptionServices.TranscribeAsync("", new PlayerData(), new CancellationToken(true));
            throw new Exception("Transcription did not honour cancellation.");
        }
        catch (OperationCanceledException) { Check(true, "cancel transcription before launching tools"); }
    }

    private static void TestTvRecording(PlaybackEngine player, string dir)
    {
        // Silent 48 kHz MPEG Layer II frames for an offline recording without a remote TV source.
        var input = Path.Combine(dir, "recording-test.mp2");
        using (var output = File.Create(input))
        {
            var frame = new byte[384];
            frame[0] = 0xff;
            frame[1] = 0xfd;
            frame[2] = 0x84;
            for (int i = 0; i < 160; i++) output.Write(frame);
        }
        string path;
        using (var recorder = player.RecordTv(new MediaItem(input, "Silent test"), dir))
        {
            path = recorder.FileName;
            WaitFor(() => recorder.State is PlaybackState.Ended or PlaybackState.Error ||
                new FileInfo(path) is { Exists: true, Length: > 4096 });
        }
        Check(File.Exists(path) && new FileInfo(path).Length > 188 && File.ReadAllBytes(path)[0] == 0x47,
            "TV recording writes a local MPEG transport stream");
    }
}
