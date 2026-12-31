using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace CloudCoreMediaPlayer;

internal sealed record TvChannel(string Id, string Name, string Group, string Address, Uri? Logo)
{
    // Favourites must survive changes to signed playback URLs without storing those URLs.
    internal string Key { get; } = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        Id.Length > 0 ? "id\n" + Id : "name\n" + Name + "\n" + Group)));
}

internal sealed record TvProgramme(DateTimeOffset Start, DateTimeOffset Stop, string Title)
{
    public string TimeSlot => $"{Start.LocalDateTime:ddd HH:mm} – {Stop.LocalDateTime:HH:mm}";
}

internal sealed class TvGuide
{
    private readonly Dictionary<string, List<TvProgramme>> _shows = new(StringComparer.OrdinalIgnoreCase);
    public int Count { get; private set; }

    public IEnumerable<TvProgramme> Schedule(TvChannel channel, DateTimeOffset now)
    {
        if (!_shows.TryGetValue(channel.Id, out var entries) && !_shows.TryGetValue(channel.Name, out entries))
            return [];
        return entries.Where(show => show.Stop > now).Take(30);
    }

    private static bool ReadTime(string? value, out DateTimeOffset time)
    {
        string text = value?.Trim() ?? "";
        if (text.Length > 5 && text[^5] is '+' or '-') text = text.Insert(text.Length - 2, ":");
        return DateTimeOffset.TryParseExact(text,
            ["yyyyMMddHHmmss zzz", "yyyyMMddHHmm zzz", "yyyyMMddHHmmss", "yyyyMMddHHmm"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out time);
    }

    internal static TvGuide Parse(byte[] bytes, CancellationToken token = default)
    {
        using var source = new MemoryStream(bytes, false);
        using Stream input = bytes is [0x1f, 0x8b, ..] ? new GZipStream(source, CompressionMode.Decompress) : source;
        using var xml = XmlReader.Create(input, new XmlReaderSettings
        {
            XmlResolver = null, DtdProcessing = DtdProcessing.Ignore, MaxCharactersInDocument = 48L * 1024 * 1024
        });
        var result = new TvGuide();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (xml.Read())
        {
            token.ThrowIfCancellationRequested();
            if (xml.NodeType != XmlNodeType.Element || xml.Depth != 1) continue;
            if (xml.LocalName == "channel" && xml.GetAttribute("id") is { Length: > 0 and < 512 } id)
            {
                using var sub = xml.ReadSubtree();
                if (names.Count < 10000 && sub.ReadToFollowing("display-name"))
                    names.TryAdd(sub.ReadElementContentAsString().Trim(), id);
            }
            else if (xml.LocalName == "programme" && xml.GetAttribute("channel") is { Length: > 0 and < 512 } channel &&
                ReadTime(xml.GetAttribute("start"), out var start) && ReadTime(xml.GetAttribute("stop"), out var stop) && stop > start)
            {
                using var sub = xml.ReadSubtree();
                if (!sub.ReadToFollowing("title")) continue;
                var title = sub.ReadElementContentAsString().Trim();
                if (title.Length == 0) continue;
                if (++result.Count > 150000) throw new InvalidDataException("The TV guide is too large.");
                if (!result._shows.TryGetValue(channel, out var entries)) result._shows[channel] = entries = [];
                entries.Add(new(start, stop, title[..Math.Min(title.Length, 512)]));
            }
        }
        if (result.Count == 0) throw new InvalidDataException("No valid XMLTV programmes were found.");
        foreach (var schedule in result._shows.Values) schedule.Sort((a, b) => a.Start.CompareTo(b.Start));
        foreach (var (name, id) in names)
            if (name.Length > 0 && result._shows.TryGetValue(id, out var schedule))
                result._shows.TryAdd(name, schedule);
        return result;
    }
}

internal static class TvFeed
{
    private const int PlaylistLimit = 8 * 1024 * 1024, GuideLimit = 24 * 1024 * 1024;
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(10), PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }) { Timeout = TimeSpan.FromSeconds(40) };

    internal static Uri WebAddress(string text)
    {
        if (text.Length > 8192 || text.Any(char.IsControl) || text.Contains('\\') ||
            !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")
            || uri.UserInfo.Length > 0 || string.IsNullOrEmpty(uri.IdnHost))
            throw new InvalidDataException("Enter an HTTP or HTTPS address without embedded credentials.");
        return uri;
    }

    // Never send cookies, Windows credentials or follow redirects supplied by a playlist.
    internal static async Task<byte[]> DownloadAsync(Uri url, int limit, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("CloudCoreMediaPlayer/1.0");
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if ((int)response.StatusCode is >= 300 and <= 399)
            throw new InvalidDataException("This URL redirects. Enter the final address directly.");
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("Feed exceeds the size limit.");
        await response.Content.LoadIntoBufferAsync(limit, token).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
    }

    internal static async Task<byte[]> ReadAsync(Uri? remote, string? path, bool guide, CancellationToken token)
    {
        int limit = guide ? GuideLimit : PlaylistLimit;
        if (remote != null) return await DownloadAsync(remote, limit, token).ConfigureAwait(false);
        await using var file = File.OpenRead(path!);
        if (file.Length > limit) throw new InvalidDataException("Feed exceeds the size limit.");
        var bytes = new byte[(int)file.Length];
        await file.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }

    private static readonly Regex Attribute = new(
        """(?i)\b(tvg-id|tvg-name|tvg-logo|group-title)\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s,]+))""",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static Uri? Resolve(Uri? origin, string value)
    {
        if (value.Length is 0 or > 8192 || value.Any(char.IsControl) || value.Contains('\\') || value.StartsWith("//")) return null;
        if (Uri.TryCreate(value, UriKind.Absolute, out var absolute) && !absolute.IsFile)
            return absolute.UserInfo.Length == 0 ? absolute : null;
        if (value.Contains(':') || origin == null || !Uri.TryCreate(origin, value, out var relative)
            || relative.GetLeftPart(UriPartial.Authority) != origin.GetLeftPart(UriPartial.Authority)) return null;
        return relative;
    }

    internal static List<TvChannel> Channels(byte[] data, Uri? origin, CancellationToken token = default)
    {
        if (data.Length > PlaylistLimit) throw new InvalidDataException("Playlist exceeds the size limit.");
        string text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF').Trim();
        var result = new List<TvChannel>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string address, string name, string group, string id, string logo)
        {
            token.ThrowIfCancellationRequested();
            var url = Resolve(origin, address.Trim());
            if (url == null || !MediaFiles.TryStream(url.AbsoluteUri, out var media) || !seen.Add(media.Source)) return;
            var image = Resolve(origin, logo.Trim());
            // Only load same-origin web images. Never let a remote feed probe arbitrary logo hosts.
            if (image == null || origin == null || image.Scheme is not ("http" or "https") ||
                image.GetLeftPart(UriPartial.Authority) != origin.GetLeftPart(UriPartial.Authority)) image = null;
            static string Label(string value, string fallback)
            {
                value = value.Trim();
                return value.Length is 0 or > 256 || value.Any(char.IsControl) || value.Contains("://") ? fallback : value;
            }
            result.Add(new(Label(id, ""), Label(name, media.Title), Label(group, "Other"), media.Source, image));
        }

        if (text.StartsWith('{') || text.StartsWith('['))
        {
            using var json = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 16 });
            var rows = json.RootElement;
            if (rows.ValueKind == JsonValueKind.Object &&
                (rows.TryGetProperty("channels", out var list) || rows.TryGetProperty("data", out list))) rows = list;
            if (rows.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Expected a JSON channel list.");
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object) continue;
                string Field(params string[] keys)
                {
                    foreach (var key in keys)
                        if (row.TryGetProperty(key, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                            return value.ToString();
                    return "";
                }
                Add(Field("url", "stream_url", "hls_url"), Field("name", "title"), Field("group", "category"),
                    Field("tvg_id", "id"), Field("logo", "logo_url"));
                if (result.Count == 10000) break;
            }
        }
        else
        {
            string title = "", group = "", id = "", logo = "";
            using var lines = new StringReader(text);
            while (lines.ReadLine() is { } raw)
            {
                token.ThrowIfCancellationRequested();
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("#EXT-X-", StringComparison.OrdinalIgnoreCase))
                {
                    if (origin == null) throw new InvalidDataException("Open a local HLS video with Open files.");
                    return [new("", origin.Host, "Live", origin.AbsoluteUri, null)];
                }
                if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
                {
                    title = group = id = logo = "";
                    if (line.Length > 8192) continue;
                    char quote = '\0';
                    int comma = 0;
                    for (; comma < line.Length; ++comma)
                    {
                        var c = line[comma];
                        if (c == ',' && quote == '\0') break;
                        if (quote == c) quote = '\0';
                        else if (quote == '\0' && c is '"' or '\'') quote = c;
                    }
                    foreach (Match match in Attribute.Matches(line[..comma]))
                    {
                        string value = match.Groups[2].Value + match.Groups[3].Value + match.Groups[4].Value;
                        switch (match.Groups[1].Value.ToLowerInvariant())
                        {
                            case "tvg-id": id = value; break;
                            case "tvg-name": title = value; break;
                            case "tvg-logo": logo = value; break;
                            case "group-title": group = value; break;
                        }
                    }
                    if (comma < line.Length - 1) title = line[(comma + 1)..];
                }
                else if (line.StartsWith("#EXTGRP:", StringComparison.OrdinalIgnoreCase)) group = line[8..];
                else if (line[0] != '#')
                {
                    Add(line, title, group, id, logo);
                    title = group = id = logo = "";
                    if (result.Count == 10000) break;
                }
            }
        }
        if (result.Count == 0) throw new InvalidDataException("No supported channels found. Check the playlist or JSON feed.");
        return result;
    }
}
