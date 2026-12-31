using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudCoreMediaPlayer;

// Parse published catalog data only. No script execution, guessed API routes or background crawling.
internal static class ProviderCatalog
{
    private const int MaxItems = 10000;
    private static readonly Regex Tags = Pattern(@"<(?<tag>a|video|source|img|link|div|li|button|article)\b(?<attrs>[^<>]*)>");
    private static readonly Regex Attributes = Pattern("""(?<key>[a-z_][a-z0-9_:-]*)\s*=\s*(?:"(?<val>[^"]*)"|'(?<val>[^']*)'|(?<val>[^\s"'<>]+))""");
    private static readonly Regex StripTags = Pattern("<[^<>]*>");
    private static Regex Pattern(string pattern) => new(pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static Uri? Link(Uri origin, string? text, bool sameOrigin = false)
    {
        string raw = text?.Trim() ?? "";
        if (raw.Length is 0 or > 8192 || raw.Any(char.IsControl) || raw.Contains('\\') || raw.StartsWith('#') ||
            !Uri.TryCreate(origin, raw, out var uri) || uri.Scheme is not ("https" or "http") || uri.UserInfo != "" ||
            uri.IsLoopback || uri.Port == 0 || string.IsNullOrEmpty(uri.Host)) return null;
        if (sameOrigin && origin.GetLeftPart(UriPartial.Authority) != uri.GetLeftPart(UriPartial.Authority)) return null;
        return uri;
    }

    private static string Clean(string? value, string fallback)
    {
        string text = WebUtility.HtmlDecode(value ?? "").Trim();
        return text.Length is 0 or > 220 || text.Any(char.IsControl) || text.Contains("://") ? fallback : text;
    }

    private static string FileTitle(Uri uri)
    {
        string name = Uri.UnescapeDataString(uri.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault() ?? "");
        return Clean(Path.GetFileNameWithoutExtension(name), uri.Host);
    }

    internal static async Task<List<MovieCard>> Movies(Uri origin, CancellationToken token)
    {
        var bytes = await TvFeed.ReadAsync(origin, null, false, token).ConfigureAwait(false);
        return Parse(bytes, origin, false, token);
    }

    internal static async Task<List<MovieCard>> Directory(Uri origin, CancellationToken token)
    {
        var directory = new Uri(origin, "server-list.php");
        byte[] data = await TvFeed.DownloadAsync(directory, 512 * 1024, token).ConfigureAwait(false);
        using var json = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 8 });
        if (!json.RootElement.TryGetProperty("servers", out var servers) || servers.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException();
        var cards = new List<MovieCard>();
        foreach (var row in servers.EnumerateArray().Take(100))
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("href", out var href) ||
                href.ValueKind != JsonValueKind.String || Link(origin, href.GetString(), true) is not { } link ||
                !row.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String) continue;
            cards.Add(new MovieCard(Clean(name.GetString(), "Server"), "Servers", link, null, Folder: true));
        }
        if (cards.Count == 0) throw new InvalidDataException();
        return cards;
    }

    internal static async Task<List<TvChannel>> Live(Uri origin, CancellationToken token)
    {
        var bytes = await TvFeed.ReadAsync(origin, null, false, token).ConfigureAwait(false);
        var cards = Parse(bytes, origin, true, token);
        // Follow at most one playlist advertised by the TV landing page, only on its own origin.
        if (cards.All(c => c.Folder) && cards.FirstOrDefault() is { } list)
        {
            origin = list.Source;
            bytes = await TvFeed.ReadAsync(origin, null, false, token).ConfigureAwait(false);
            cards = Parse(bytes, origin, true, token);
        }
        var channels = cards.Where(c => !c.Folder).Select(c => new TvChannel(c.GuideId,
            c.Title, c.Category, c.Source.AbsoluteUri, c.Poster)).ToList();
        if (channels.Count == 0) throw new InvalidDataException("Select a direct TV feed.");
        return channels;
    }

    internal static List<MovieCard> Parse(byte[] bytes, Uri origin, bool tv, CancellationToken token = default)
    {
        if (bytes.Length > 8 * 1024 * 1024) throw new InvalidDataException("Catalog too large.");
        string text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Trim();
        var result = new List<MovieCard>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? address, string? title, string? group, string? poster, string? year, bool folder, string id = "")
        {
            token.ThrowIfCancellationRequested();
            var url = Link(origin, address, folder);
            if (url == null || (folder && url == origin) || !seen.Add(url.AbsoluteUri) || result.Count >= MaxItems) return;
            result.Add(new MovieCard(Clean(title, FileTitle(url)), Clean(group, tv ? "Live TV" : "Movies"),
                url, Link(origin, poster, true), Clean(year, ""), folder) { GuideId = Clean(id, "") });
        }

        if (text.StartsWith('<'))
        {
            foreach (Match tag in Tags.Matches(text))
            {
                if (result.Count >= MaxItems) break;
                if (tag.Length > 8192) continue;
                token.ThrowIfCancellationRequested();
                string kind = tag.Groups["tag"].Value.ToLowerInvariant();
                if (kind == "img") continue;
                var attributes = ReadAttributes(tag.Groups["attrs"].Value);
                string Field(params string[] keys) => keys.Select(k => attributes.GetValueOrDefault(k)).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
                string source = Field("data-stream", "data-hls", "data-file", "data-video", "data-url", "data-link", "href", "src");
                var url = Link(origin, source);
                if (url == null) continue;
                if (!tv && url.AbsolutePath.EndsWith("/post.php", StringComparison.OrdinalIgnoreCase))
                {
                    var query = System.Web.HttpUtility.ParseQueryString(url.Query);
                    if (query["download"] is string file &&
                        MediaFiles.VideoExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                        Add(source, Path.GetFileNameWithoutExtension(file), "Video files", null, "", false);
                    continue;
                }
                if (!tv && url.AbsolutePath.EndsWith("/cloud-file.php", StringComparison.OrdinalIgnoreCase) &&
                    url.Query.StartsWith("?post=", StringComparison.OrdinalIgnoreCase))
                {
                    Add(source, "Play cloud video", "Cloud link", null, "", false);
                    continue;
                }
                string ext = Path.GetExtension(url.AbsolutePath);
                bool feed = ext.Equals(".json", StringComparison.OrdinalIgnoreCase) || ext.Equals(".m3u", StringComparison.OrdinalIgnoreCase) ||
                    (kind == "link" && Field("type").Contains("json", StringComparison.OrdinalIgnoreCase));
                bool direct = MediaFiles.VideoExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase) ||
                    ext.Equals(".m3u8", StringComparison.OrdinalIgnoreCase) || kind is "source" or "video" ||
                    Field("data-stream", "data-hls", "data-file", "data-video").Length > 0;
                string label = Field("data-name", "data-title", "title", "aria-label");
                string image = Field("data-poster", "poster", "data-logo", "data-image");
                if (kind == "a")
                {
                    int pos = tag.Index + tag.Length;
                    int end = text.IndexOf("</a", pos, Math.Min(text.Length - pos, 4000), StringComparison.OrdinalIgnoreCase);
                    if (end >= pos)
                    {
                        string inner = text[pos..end];
                        if (Tags.Match(inner) is { Success: true } child && child.Groups["tag"].Value.Equals("img", StringComparison.OrdinalIgnoreCase))
                        {
                            var img = ReadAttributes(child.Groups["attrs"].Value);
                            if (image == "") image = img.GetValueOrDefault("data-src") ?? img.GetValueOrDefault("src") ?? "";
                            if (label == "") label = img.GetValueOrDefault("alt") ?? "";
                        }
                        if (label == "") label = StripTags.Replace(inner, " ").Trim();
                    }
                }
                bool folder = kind == "a" && !tv && source is not ("../" or "./" or "/") &&
                    !url.AbsolutePath.Contains("/../") && (url.AbsolutePath.EndsWith('/') ||
                    image != "" && (url.AbsolutePath.Contains("/movie", StringComparison.OrdinalIgnoreCase) ||
                    url.AbsolutePath.Contains("/watch", StringComparison.OrdinalIgnoreCase)));
                if (direct || feed || folder)
                    Add(source, label, Field("data-category", "data-group", "data-genre"), image, Field("data-year"), !direct, Field("data-id", "tvg-id"));
            }
        }
        else if (text.StartsWith('[') || text.StartsWith('{'))
        {
            using var json = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 24 });
            void Rows(JsonElement row, string category)
            {
                if (result.Count >= MaxItems) return;
                token.ThrowIfCancellationRequested();
                if (row.ValueKind == JsonValueKind.Array)
                {
                    foreach (var child in row.EnumerateArray())
                    {
                        if (result.Count >= MaxItems) break;
                        Rows(child, category);
                    }
                    return;
                }
                if (row.ValueKind != JsonValueKind.Object) return;
                var fields = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
                foreach (var field in row.EnumerateObject().Take(128)) fields[field.Name] = field.Value;
                string Value(params string[] keys)
                {
                    foreach (string key in keys)
                        if (fields.TryGetValue(key, out var v))
                        {
                            if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("name", out var nested)) v = nested;
                            if (v.ValueKind is JsonValueKind.String or JsonValueKind.Number && v.ToString().Trim() != "") return v.ToString();
                        }
                    return "";
                }
                string name = Value("name", "title", "channel_name", "movie_name", "filename");
                string group = Value("category", "category_name", "group", "group_title", "genre", "type_name", "type");
                if (group == "") group = category;
                string address = Value("stream_url", "streamUrl", "stream_link", "stream", "play_url", "video_url", "movie_url",
                    "channel_url", "file_url", "download_url", "hls", "m3u8", "file", "src", "url", "link", "source", "path");
                bool post = !tv && Link(origin, address, true) is { } detail &&
                    detail.AbsolutePath.EndsWith("/post.php", StringComparison.OrdinalIgnoreCase) &&
                    detail.Query.StartsWith("?post=", StringComparison.OrdinalIgnoreCase) && !detail.Query.Contains("&download=");
                if (address != "") Add(address, name, group, Value("poster", "poster_url", "poster_path", "thumbnail", "image", "logo", "channel_logo", "icon"),
                    Value("year", "release_year"), post, Value("tvg-id", "tvg_id", "epg_channel_id", "id"));
                foreach (string field in new[] { "data", "results", "movies", "items", "videos", "files", "channels", "categories", "groups", "list", "streams" })
                    if (fields.TryGetValue(field, out var child))
                        Rows(child, group != "" ? group : name);
            }
            Rows(json.RootElement, "");
        }
        else
        {
            foreach (var channel in TvFeed.Channels(bytes, origin, token))
                Add(channel.Address, channel.Name, channel.Group, channel.Logo?.AbsoluteUri, "", false, channel.Id);
        }
        if (result.Count == 0) throw new InvalidDataException("No supported media links found.");
        return result;
    }

    private static Dictionary<string, string> ReadAttributes(string attributes)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match attr in Attributes.Matches(attributes))
            result[attr.Groups["key"].Value] = WebUtility.HtmlDecode(attr.Groups["val"].Value);
        return result;
    }
}
