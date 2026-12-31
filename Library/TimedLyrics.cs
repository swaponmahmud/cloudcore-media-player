using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal static class TimedLyrics
{
    internal static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
    {
        Timeout=TimeSpan.FromSeconds(12), MaxResponseContentBufferSize=1024*1024
    };

    internal static string Cache(string source, string? root=null)
    {
        var identity = source + "\n" + File.GetLastWriteTimeUtc(source).Ticks;
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        return Path.Combine(root ?? PlayerData.Root,"lyrics",key+".lrc");
    }

    internal static async Task<bool> Fetch(HttpClient client, Song tags, long duration, string path, CancellationToken cancel)
    {
        string title = tags.Title, artist = tags.Artist;
        if (artist is "" or "Unknown artist")
        {
            var pair = Path.GetFileNameWithoutExtension(tags.Path).Split(" - ", 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2) return false;
            artist = pair[0];
            title = pair[1];
        }
        if (duration is < 1 or > 3600 || string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title) ||
            artist.Length > 256 || title.Length > 256) return false;
        string url = "https://lrclib.net/api/get?artist_name="+Uri.EscapeDataString(artist)
            +"&track_name="+Uri.EscapeDataString(title)+"&duration="+duration;
        using var request = new HttpRequestMessage(HttpMethod.Get,url);
        request.Headers.UserAgent.ParseAdd($"CCPlayer/{typeof(TimedLyrics).Assembly.GetName().Version!.ToString(3)} (https://cloudcoresoft.com/)");
        using var response = await client.SendAsync(request,cancel).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return false;
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false));
        if (json.RootElement.ValueKind != JsonValueKind.Object ||
            !json.RootElement.TryGetProperty("syncedLyrics",out var text) || text.ValueKind!=JsonValueKind.String ||
            text.GetString() is not { Length: >0 and < 300000 } data) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            await File.WriteAllTextAsync(temp,data,cancel).ConfigureAwait(false);
            if (Lyric.Read(temp).Length==0) return false;
            cancel.ThrowIfCancellationRequested();
            File.Move(temp,path,true);
            return true;
        }
        finally { File.Delete(temp); }
    }
}
