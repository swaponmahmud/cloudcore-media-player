using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private sealed class FakeGitHub : HttpMessageHandler
    {
        public required Func<string, HttpResponseMessage> Reply { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.Method != HttpMethod.Get) throw new InvalidOperationException("Unexpected update method");
            var response = Reply(request.RequestUri!.AbsoluteUri);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private sealed class InlineProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    // Optional integration checks. Never launch an installer from the smoke test.
    private static async Task VerifyUpdateFeed(Version expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var client = GitHubUpdates.Shared;
        var update = await client.CheckAsync(new Version(0, 0, 0), true, timeout.Token);
        Check(update?.Version == expected, "live CC Player release matches " + expected);
        using var installer = new UpdateInstaller();
        await installer.PrepareAsync(client, update!, null, timeout.Token);
        Check(true, "live installer metadata and SHA-256 " + update!.Sha256);
    }

    private static void TestUpdateDialog(string setup)
    {
        var bytes = File.ReadAllBytes(setup);
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(setup).FileVersion!;
        string tag = $"cloud-core-media-player-v{version}-preview.1";
        string url = $"{GitHubUpdates.Releases}/download/{tag}/Setup.exe";
        var asset = new { name = "Setup.exe", size = bytes.Length, state = "uploaded", browser_download_url = url,
            digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes)) };
        var json = JsonSerializer.Serialize(new[] { new { tag_name = tag, draft = false, prerelease = true, assets = new[] { asset } } });
        int downloads = 0;
        using var http = new HttpClient(new FakeGitHub
        {
            Reply = uri =>
            {
                if (uri != url) return new(HttpStatusCode.OK) { Content = new StringContent(json) };
                if (++downloads <= GitHubUpdates.Attempts) throw new TaskCanceledException("Simulated timeout");
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }
        });
        var about = new AboutWindow(new GitHubUpdates(http, TimeSpan.FromMilliseconds(8)), new Version(1, 2, 6))
        {
            ShowInTaskbar = false, ShowActivated = false, Left = -5000, Top = -5000,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        void Click()
        {
            // Pump real WPF input so asynchronous callbacks use the window's dispatcher.
            var action = about.Dispatcher.InvokeAsync(() =>
                about.UpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            WaitFor(() => action.Task.IsCompleted);
            action.Task.GetAwaiter().GetResult();
        }
        try
        {
            about.Show();
            about.IncludePreviews.IsChecked = false;
            Click();
            WaitFor(() => (string)about.UpdateButton.Content == "Check for updates");
            Check(about.UpdateStatus.Text.Contains("stable"), "About can exclude preview releases");
            about.IncludePreviews.IsChecked = true;
            Click();
            WaitFor(() => (string)about.UpdateButton.Content == "Download update");
            Check(about.UpdateStatus.Text.Contains(version) && about.ReleaseLink.NavigateUri.AbsoluteUri.EndsWith(tag),
                "About displays the new version and release link");
            Check(about.BrowserDownload.IsVisible && about.DownloadLink.NavigateUri.AbsoluteUri == url,
                "About offers the selected installer in the browser");
            Click();
            WaitFor(() => (string)about.UpdateButton.Content == "Download update");
            Check(downloads == 3 && about.UpdateStatus.Text.Contains("timed out") &&
                about.BrowserDownload.IsVisible && about.DownloadLink.NavigateUri.AbsoluteUri == url,
                "About keeps manual download available after three timeouts");
            Render(about, "about-retry");
            Click();
            WaitFor(() => (string)about.UpdateButton.Content != "Cancel", 30000);
            Check((string)about.UpdateButton.Content == "Install update" && about.IsVisible,
                "verified installer awaits confirmation in About. " + about.UpdateStatus.Text);
        }
        finally { about.Close(); }
    }

    private static async Task TestUpdates(string dir)
    {
        await TestUpdateRetries(dir);
        const string repo = "swaponmahmud/cloudcore-media-player";
        const string feed = $"https://api.github.com/repos/{repo}/releases?per_page=100";
        const string downloads = $"https://github.com/{repo}/releases/download/";
        const string stable = "cloud-core-media-player-v1.2.7";
        const string preview = "cloud-core-media-player-v1.2.10-preview.1";
        var bytes = new byte[1024 * 1024];
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var installed = new Version(1, 2, 6);
        var path = Path.Combine(dir, "update-test.bin");

        object Release(string tag, bool draft = false, string? url = null, string? digest = null,
            string name = "Setup.exe") => new
        {
            tag_name = tag, draft, prerelease = tag.Contains("-preview."),
            assets = new[] { new { id = 49172L, name, state = "uploaded", size = bytes.Length,
                digest = digest ?? "sha256:" + hash, browser_download_url = url ?? $"{downloads}{tag}/{name}" } }
        };
        static async Task Reject<T>(Func<Task> action, string label) where T : Exception
        {
            try { await action(); }
            catch (T) { Check(true, label); return; }
            throw new InvalidOperationException(label);
        }

        string json = "[]";
        var fake = new FakeGitHub { Reply = uri => uri == feed
            ? new(HttpStatusCode.OK) { Content = new StringContent(json) }
            : throw new InvalidOperationException($"Unexpected update URL {uri}") };
        using var http = new HttpClient(fake);
        var updates = new GitHubUpdates(http);
        Task<PlayerUpdate?> Find(bool previews, params object[] releases)
        {
            json = JsonSerializer.Serialize(releases);
            return updates.CheckAsync(installed, previews, CancellationToken.None);
        }
        Check(await Find(true, Release("v1.2.6"), Release("v1.2.5"), Release("v9.0.0", draft: true),
            Release("unrelated-v2.0.0")) is null, "ignore current, older, draft and unrelated releases");
        var update = await Find(false, Release(preview), Release(stable));
        Check(update?.Tag == stable && !update.IsPreview, "stable channel skips previews");
        Check((await updates.CheckAsync(new Version(1,2,10),true,CancellationToken.None,previous:true))?.Tag==stable,
            "rollback skips current version including previews");
        Check(await updates.CheckAsync(installed,true,CancellationToken.None,previous:true)==null,
            "rollback never offers a newer installer");
        Check((await Find(true, Release(stable), Release(preview)))?.Tag == preview,
            "compare preview versions numerically");
        Check((await Find(true, Release(preview), Release("v1.2.10")))?.Tag == "v1.2.10",
            "prefer stable over the same preview version");
        await Reject<InvalidDataException>(() => Find(false, Release(stable, name: "other.exe")), "missing Setup.exe");
        await Reject<InvalidDataException>(() => Find(false, Release(stable, digest: "sha256:123")), "bad digest");
        await Reject<InvalidDataException>(() => Find(false, Release(stable, url: $"{downloads}v1.1.1/Setup.exe")),
            "asset must match the advertised tag");

        int calls = 0;
        using (var alternate = new HttpClient(new FakeGitHub
        {
            Reply = uri => ++calls switch
            {
                1 or 2 when uri == update!.Download => new(HttpStatusCode.GatewayTimeout),
                3 when uri == $"https://api.github.com/repos/{repo}/releases/assets/49172" =>
                    new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) },
                _ => throw new InvalidOperationException("Unexpected GitHub fallback request.")
            }
        }))
        {
            await new GitHubUpdates(alternate, TimeSpan.Zero).DownloadAsync(update!,path,null,CancellationToken.None);
            Check(calls == 3 && File.ReadAllBytes(path).SequenceEqual(bytes), "third attempt uses selected GitHub asset ID");
            File.Delete(path);
        }
        int feedCalls = 0;
        using (var interrupted = new HttpClient(new FakeGitHub
        {
            Reply = _ => ++feedCalls == 1 ? throw new TaskCanceledException() :
                new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new[] { Release(stable) })) }
        }))
        {
            var found = await new GitHubUpdates(interrupted, TimeSpan.Zero).CheckAsync(installed, true, CancellationToken.None);
            Check(feedCalls == 2 && found?.Tag == stable, "recover from an interrupted GitHub feed check");
        }

        const string cdn = "https://release-assets.githubusercontent.com/download?token=example";
        string location = cdn;
        byte[] payload = bytes;
        fake.Reply = uri => uri switch
        {
            downloads + stable + "/Setup.exe" => new(HttpStatusCode.Redirect) { Headers = { Location = new Uri(location) } },
            cdn => new(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) },
            _ => throw new InvalidOperationException($"Unexpected download URL {uri}")
        };
        Task Download(IProgress<int>? progress = null, CancellationToken token = default) =>
            updates.DownloadAsync(update!, path, progress, token);
        int percent = -1;
        await Download(new InlineProgress(value => percent = value));
        Check(percent == 100 && File.ReadAllBytes(path).SequenceEqual(bytes), "complete verified GitHub download");
        File.Delete(path);
        foreach (var target in new[] { "https://release-assets.githubusercontent.com.example.org/x",
                     "http://release-assets.githubusercontent.com/x" })
        {
            location = target;
            await Reject<InvalidDataException>(() => Download(), "reject unsafe redirect before following it");
        }
        location = cdn;
        payload = bytes[..1000];
        await Reject<InvalidDataException>(() => Download(), "reject truncated download");
        payload = bytes.ToArray();
        payload[0] = 1;
        await Reject<InvalidDataException>(() => Download(), "reject incorrect SHA-256");
        Check(!File.Exists(path), "invalid downloads leave no installer");
        payload = bytes;
        using var stop = new CancellationTokenSource();
        await Reject<OperationCanceledException>(() => Download(new InlineProgress(_ => stop.Cancel()), stop.Token),
            "cancel an in-progress download");
        Check(!File.Exists(path), "cancelled download leaves no installer");
    }
}
