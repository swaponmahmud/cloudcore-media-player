using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal static class TvNetwork
{
    // Never put an Xtream password into queue items, logs, favourites or exported M3U files.
    private static readonly ConcurrentDictionary<string, string> Sources = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string> Routes = new(StringComparer.Ordinal);

    internal static MediaItem Resolve(MediaItem item)
    {
        if (item.IsLocal) return item;
        string key = Routes.TryGetValue(item.Source, out string? alternate) ? alternate : item.Source;
        return item with { Source = Sources.TryGetValue(key, out string? actual) ? actual : key };
    }

    internal static void Route(string key, string? alternate)
    {
        if (alternate == null) Routes.TryRemove(key, out _);
        else Routes[key] = alternate;
    }

    internal static void Clear()
    {
        Sources.Clear();
        Routes.Clear();
    }

    internal static Uri Endpoint(string address, string user, string password)
    {
        if (!Uri.TryCreate(address.TrimEnd('/') + "/", UriKind.Absolute, out var server) ||
            server.Scheme != "https" || server.UserInfo != "" || server.Query != "" || server.Fragment != "" ||
            server.Port <= 0 || !Valid(user) || !Valid(password))
            throw new InvalidDataException("Use the HTTPS server base address and both login fields.");
        return new Uri(server, $"player_api.php?username={Uri.EscapeDataString(user)}&password={Uri.EscapeDataString(password)}&action=get_live_streams");

        static bool Valid(string field) => field.Length is > 0 and <= 512 && field is not "." and not ".." && !field.Any(char.IsControl);
    }

    internal static async Task<List<TvChannel>> Xtream(string address, string user, string password, CancellationToken token)
    {
        Uri api = Endpoint(address.Trim(), user, password);
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            MaxResponseContentBufferSize = 24 * 1024 * 1024, Timeout = TimeSpan.FromSeconds(45)
        };
        byte[] bytes = await client.GetByteArrayAsync(api, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return Parse(bytes, api, user, password, token);
    }

    internal static List<TvChannel> Parse(byte[] bytes, Uri api, string user, string password, CancellationToken token = default)
    {
        using var data = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
        if (data.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The server did not return a live channel list. Check your subscription.");
        var result = new List<TvChannel>();
        string prefix = $"live/{Uri.EscapeDataString(user)}/{Uri.EscapeDataString(password)}/";
        foreach (var row in data.RootElement.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (row.ValueKind != JsonValueKind.Object) continue;
            string id = Field(row, "stream_id");
            if (id.Length is 0 or > 16 || !id.All(char.IsAsciiDigit)) continue;
            string name = Field(row, "name");
            string group = Field(row, "category_name");
            if (group == "") group = ("Group " + Field(row, "category_id")).TrimEnd();
            string guide = Field(row, "epg_channel_id");
            string key = "cc-xtream://" + Guid.NewGuid().ToString("N");
            Sources[key] = new Uri(api, prefix + id + ".ts").AbsoluteUri;
            result.Add(new TvChannel(guide == "" ? api.Host + "/" + id : guide,
                name == "" ? "Channel " + id : name, group, key, null));
            if (result.Count >= 20000) break;
        }
        if (result.Count == 0) throw new InvalidDataException("No live channels were available.");
        return result;

        static string Field(JsonElement row, string name)
        {
            if (!row.TryGetProperty(name, out var value) || value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return "";
            string text = value.ToString().Trim();
            return text.Length <= 200 && !text.Any(char.IsControl) ? text : "";
        }
    }
}

internal sealed record TvSchedule(TvChannel Channel, string Folder, DateTimeOffset Start, DateTimeOffset End)
{
    internal PlaybackEngine.TvCapture? Capture { get; set; }
    public override string ToString() => $"{(Capture == null ? "Queued" : "REC")}   {Start.LocalDateTime:dd MMM HH:mm} – {End.LocalDateTime:HH:mm}   {Channel.Name}";
    internal bool Due(DateTimeOffset now) => Capture == null && now >= Start && now < End;
}
