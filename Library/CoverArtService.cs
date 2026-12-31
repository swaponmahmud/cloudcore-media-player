using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal sealed class CoverArtService(HttpClient client)
{
    internal static readonly CoverArtService Shared = new(new HttpClient(new SocketsHttpHandler
    {
        UseCookies=false, AllowAutoRedirect=false, ConnectTimeout=TimeSpan.FromSeconds(5),
        PooledConnectionLifetime=TimeSpan.FromMinutes(5)
    }) { Timeout=TimeSpan.FromSeconds(10) });
    private static readonly SemaphoreSlim Gate = new(1,1);
    private static long _nextQuery;

    internal static string Cache(string path,string? root=null)
    {
        string key=path+"\n"+File.GetLastWriteTimeUtc(path).Ticks;
        return Path.Combine(root ?? PlayerData.Root,"covers",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))+".jpg");
    }

    internal static bool Permitted(bool optedIn, bool oneTime, bool privateMode, bool testing) =>
        (optedIn || oneTime) && !privateMode && !testing;

    private static string Escape(string text) => text.Replace("\\","\\\\").Replace("\"","\\\"");
    private static bool Same(string? a,string b) => string.Equals(a?.Trim(),b,StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<Guid> Match(JsonElement result,string artist,string title)
    {
        foreach (var recording in result.GetProperty("recordings").EnumerateArray().Take(5))
        {
            if (!Same(recording.GetProperty("title").GetString(),title) ||
                !recording.TryGetProperty("artist-credit",out var credits) ||
                !credits.EnumerateArray().Any(c =>
                    (c.TryGetProperty("name",out var name) && Same(name.GetString(),artist)) ||
                    (c.TryGetProperty("artist",out var art) && art.TryGetProperty("name",out var n) && Same(n.GetString(),artist))) ||
                !recording.TryGetProperty("releases",out var releases)) continue;
            foreach (var release in releases.EnumerateArray())
            {
                if (release.TryGetProperty("status",out var status) && !Same(status.GetString(),"Official")) continue;
                if (release.TryGetProperty("id",out var id) && id.TryGetGuid(out var uuid)) yield return uuid;
            }
        }
    }

    internal static bool AllowedImage(Uri url,Guid id)
    {
        if (!url.IsAbsoluteUri || url.Scheme!="https" || !url.IsDefaultPort ||
            url.UserInfo.Length!=0 || url.Fragment.Length!=0) return false;
        string path=url.AbsolutePath;
        if(url.IdnHost=="coverartarchive.org")
            return path.StartsWith($"/release/{id:D}/",StringComparison.OrdinalIgnoreCase) &&
                path.EndsWith("-500.jpg",StringComparison.OrdinalIgnoreCase);
        return (url.IdnHost=="archive.org" || url.IdnHost.EndsWith(".archive.org",StringComparison.OrdinalIgnoreCase)) &&
            path.Contains($"/mbid-{id:D}/mbid-{id:D}-",StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase);
    }

    private async Task<byte[]?> Get(Uri url,Guid? album,CancellationToken token)
    {
        for(int hops=0;hops<6;hops++)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            request.Headers.UserAgent.ParseAdd($"CloudCoreMediaPlayer/{typeof(CoverArtService).Assembly.GetName().Version!.ToString(3)} (https://cloudcoresoft.com/)");
            request.Headers.Accept.ParseAdd(album==null?"application/json":"image/jpeg");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if (response.StatusCode==HttpStatusCode.NotFound) return null;
            if (album is Guid id && (int)response.StatusCode is 301 or 302 or 303 or 307 or 308 &&
                response.Headers.Location is { } target && Uri.TryCreate(url,target,out var next) && AllowedImage(next,id))
            {
                url=next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            string? type=response.Content.Headers.ContentType?.MediaType;
            if (!Same(type,album==null?"application/json":"image/jpeg")) throw new InvalidDataException("Unexpected cover response.");
            await response.Content.LoadIntoBufferAsync(album==null?512*1024:2*1024*1024,token).ConfigureAwait(false);
            return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        }
        throw new InvalidDataException("Too many artwork redirects.");
    }

    internal async Task<BitmapSource?> Download(Song song,string cache,CancellationToken token)
    {
        string artist=song.Artist.Trim(), title=song.Title.Trim();
        if (artist is "" or "Unknown artist")
        {
            string[] pair=Path.GetFileNameWithoutExtension(song.Path).Split(" - ",2,StringSplitOptions.TrimEntries);
            if (pair.Length!=2) return null;
            artist=pair[0];
            title=pair[1];
        }
        static bool Valid(string s) => s.Length is >0 and <=180 && !s.Any(char.IsControl) && !s.Contains('\\') && !s.Contains("://");
        if (!Valid(artist) || !Valid(title)) return null;
        string filter=$"artist:\"{Escape(artist)}\" AND recording:\"{Escape(title)}\"";
        var lookup=new Uri("https://musicbrainz.org/ws/2/recording/?fmt=json&limit=5&query="+Uri.EscapeDataString(filter));
        await Gate.WaitAsync(token).ConfigureAwait(false);
        byte[]? data;
        try
        {
            long delay=_nextQuery-Environment.TickCount64;
            if (delay>0) await Task.Delay((int)delay,token).ConfigureAwait(false);
            _nextQuery=Environment.TickCount64+1100;
            data=await Get(lookup,null,token).ConfigureAwait(false);
        }
        finally { Gate.Release(); }
        if(data==null) return null;
        using var doc=JsonDocument.Parse(data);
        foreach(var id in Match(doc.RootElement,artist,title).Distinct().Take(2))
        {
            var bytes=await Get(new Uri($"https://coverartarchive.org/release/{id:D}/front-500"),id,token).ConfigureAwait(false);
            if (bytes==null || bytes.Length<3 || bytes[0]!=255 || bytes[1]!=216 || CoverArtLocal.Decode(bytes) is not { } image) continue;
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            string tmp=cache+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                await File.WriteAllBytesAsync(tmp,bytes,token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                File.Move(tmp,cache,true);
            }
            finally { File.Delete(tmp); }
            return image;
        }
        return null;
    }
}
