using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudCoreMediaPlayer;

internal sealed record Cue(long Start, long End, string Text);
internal sealed record CaptionResult(string Name, string? Url, int Id)
{
    public override string ToString() => Name;
}

internal static class CaptionIO
{
    private const int Limit=5*1024*1024;
    private static readonly HttpClient Client = new(new SocketsHttpHandler {AllowAutoRedirect=false,UseCookies=false,
        AutomaticDecompression=DecompressionMethods.All}) { Timeout=TimeSpan.FromSeconds(30), MaxResponseContentBufferSize=Limit };
    private static readonly Regex Times = new(@"^(?:(\d{1,3}):)?([0-5]\d):([0-5]\d)[.,](\d{1,3})\s+-->\s+(?:(\d{1,3}):)?([0-5]\d):([0-5]\d)[.,](\d{1,3})(?:\s.*)?$",RegexOptions.CultureInvariant);
    internal static bool Allowed(string? s) => Uri.TryCreate(s,UriKind.Absolute,out var uri) &&
        uri.UserInfo.Length==0 && (uri.Scheme=="https" || uri.Scheme=="http" && uri.IsLoopback);
    public static Cue[] Read(string path, string encoding)
    {
        if (new FileInfo(path).Length>Limit) throw new InvalidDataException("The subtitle exceeds 5 MiB.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var charset=encoding=="ISCII-Bengali" ? Encoding.GetEncoding(57003) : Encoding.GetEncoding(encoding);
        return Parse(File.ReadAllText(path,charset));
    }

    internal static Cue[] Parse(string text)
    {
        if (text.Length>Limit) throw new InvalidDataException("The subtitle exceeds the size limit.");
        var result=new List<Cue>();
        string[] lines=text.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n');
        for (int i=0;i<lines.Length;i++)
        {
            var match=Times.Match(lines[i].Trim());
            if(!match.Success) continue;
            long At(int n)
            {
                int hours=match.Groups[n].Success?int.Parse(match.Groups[n].Value):0;
                return (hours*3600L+int.Parse(match.Groups[n+1].Value)*60+int.Parse(match.Groups[n+2].Value))*1000+
                    int.Parse(match.Groups[n+3].Value.PadRight(3,'0'));
            }
            long begin=At(1),end=At(5);
            var s=new StringBuilder();
            while (++i<lines.Length && !string.IsNullOrWhiteSpace(lines[i]))
                if(s.Length<3000) s.AppendLine(lines[i].Trim());
            if(end<=begin || s.Length is <1 or >4096) continue;
            string title=WebUtility.HtmlDecode(Regex.Replace(s.ToString(),@"<[^>]{0,150}>|\{\\[^}]{0,160}\}","")).Trim();
            if(title.Length>0) result.Add(new(begin,end,title));
            if(result.Count>30000) throw new InvalidDataException("Too many subtitle cues.");
        }
        if(result.Count==0) throw new InvalidDataException("No timed SRT or WebVTT captions found.");
        return result.OrderBy(c=>c.Start).ToArray();
    }

    internal static string Current(Cue[] cues,long time)
    {
        int lo=0,hi=cues.Length;
        while(lo<hi)
        {
            int m=lo+(hi-lo)/2;
            if(cues[m].Start<=time) lo=m+1; else hi=m;
        }
        return lo>0 && time<cues[lo-1].End ? cues[lo-1].Text : "";
    }
    internal static string ToSrt(Cue[] cues)
    {
        static string Stamp(long t) => $"{t/3600000:00}:{t/60000%60:00}:{t/1000%60:00},{t%1000:000}";
        return string.Join("\r\n\r\n",cues.Select((c,i)=>$"{i+1}\r\n{Stamp(c.Start)} --> {Stamp(c.End)}\r\n{c.Text}"))+"\r\n";
    }

    private const string OpenSub="https://api.opensubtitles.com/api/v1/";
    private static async Task<string> Fetch(string url,string? key,CancellationToken token,int? id=null)
    {
        if (!Allowed(url)) throw new InvalidDataException("Use HTTPS for online subtitles.");
        using var msg=new HttpRequestMessage(id==null?HttpMethod.Get:HttpMethod.Post,url);
        msg.Headers.UserAgent.ParseAdd("CCPlayer/2.0.0");
        if (key!=null)
        {
            if (!url.StartsWith(OpenSub,StringComparison.Ordinal)) throw new InvalidDataException("Unexpected provider address.");
            msg.Headers.Add("Api-Key",key);
        }
        if(id!=null) msg.Content=JsonContent.Create(new {file_id=id.Value,sub_format="srt"});
        using var res=await Client.SendAsync(msg,token).ConfigureAwait(false);
        if(!res.IsSuccessStatusCode) throw new InvalidDataException($"Subtitle provider returned HTTP {(int)res.StatusCode}. Check your API key and download allowance.");
        return await res.Content.ReadAsStringAsync(token).ConfigureAwait(false);
    }

    internal static async Task<List<CaptionResult>> Search(string query,string index,string key,CancellationToken token)
    {
        if (index.Length==0 && string.IsNullOrWhiteSpace(key))
            throw new InvalidDataException("Enter your OpenSubtitles API key or set a JSON index in Preferences.");
        string raw=index.Length>0 ? await Fetch(index,null,token) :
            await Fetch(OpenSub+"subtitles?query="+Uri.EscapeDataString(query),key,token);
        using var doc=JsonDocument.Parse(raw);
        var found=new List<CaptionResult>();
        if (index.Length>0)
        {
            foreach(var row in doc.RootElement.EnumerateArray())
            {
                var title=row.GetProperty("title").GetString()??"";
                string? url=row.GetProperty("url").GetString();
                if (Allowed(url) && title.Contains(query,StringComparison.OrdinalIgnoreCase) &&
                    new Uri(url!).IdnHost==new Uri(index).IdnHost) found.Add(new(title,url,0));
                if(found.Count>=100) break;
            }
        }
        else
        {
            foreach(var row in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var a=row.GetProperty("attributes");
                foreach(var f in a.GetProperty("files").EnumerateArray())
                    found.Add(new($"{a.GetProperty("language")}  ·  {f.GetProperty("file_name")}",null,f.GetProperty("file_id").GetInt32()));
            }
        }
        return found.Take(100).ToList();
    }

    internal static async Task<Cue[]> Download(CaptionResult hit,string key,CancellationToken token)
    {
        string? url=hit.Url;
        if (url==null)
        {
            using var doc=JsonDocument.Parse(await Fetch(OpenSub+"download",key,token,hit.Id));
            url=doc.RootElement.GetProperty("link").GetString();
            if (!Allowed(url) || new Uri(url!).Scheme!="https" || new Uri(url!).IsLoopback)
                throw new InvalidDataException("The provider returned an unsupported download link.");
        }
        return Parse(await Fetch(url!,null,token));
    }
}
