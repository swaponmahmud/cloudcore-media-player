using System.Buffers.Binary;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

// Edit ordinary ID3v2.3 / v2.4 frames; reject layouts we cannot preserve losslessly.
internal static class Mp3Tags
{
    private static int Size(ReadOnlySpan<byte> data,bool sync)
    {
        if(!sync) return BinaryPrimitives.ReadInt32BigEndian(data);
        int value=0;
        foreach(var b in data)
        {
            if(b>127) throw Unsupported();
            value=(value<<7)|b;
        }
        return value;
    }

    private static void WriteSize(Span<byte> data,int bytes,bool sync)
    {
        if(!sync) { BinaryPrimitives.WriteInt32BigEndian(data,bytes);return; }
        for(int i=3;i>=0;i--) { data[i]=(byte)(bytes&127);bytes>>=7; }
    }
    private static InvalidDataException Unsupported() => new("This file uses an unsupported or damaged tag. The original is unchanged.");
    internal static void Copy(string source,string destination,string title,string artist,string album,string genre)
    {
        var fields=new Dictionary<string,string> {["TIT2"]=title,["TPE1"]=artist,["TALB"]=album,["TCON"]=genre};
        using var input=File.OpenRead(source);
        byte[] header=new byte[10]; input.ReadExactly(header);
        using var frames=new MemoryStream();
        if(header.AsSpan(0,3).SequenceEqual("ID3"u8))
        {
            if(header[3] is not (3 or 4) || header[4]!=0 || header[5]!=0) throw Unsupported();
            int count=Size(header.AsSpan(6,4),true);
            if(count>32*1024*1024 || count>=input.Length-10) throw Unsupported();
            var body=new byte[count];
            input.ReadExactly(body);
            int offset=0;
            while(offset<count)
            {
                if(body[offset]==0 && body.AsSpan(offset).IndexOfAnyExcept((byte)0)<0) break;
                if(offset+10>count) throw Unsupported();
                var id=Encoding.ASCII.GetString(body,offset,4);
                if(id.Any(c=>!char.IsAsciiLetterUpper(c)&&!char.IsAsciiDigit(c))) throw Unsupported();
                var size=Size(body.AsSpan(offset+4,4),header[3]==4);
                if(size<1 || size>count-offset-10) throw Unsupported();
                if(!fields.ContainsKey(id)) frames.Write(body,offset,10+size);
                offset+=size+10;
            }
        }
        else
        {
            if(header[0]!=255 || (header[1]&224)!=224) throw Unsupported();
            header=[73,68,51,3,0,0,0,0,0,0];input.Position=0;
        }
        bool v4=header[3]==4;
        foreach(var (key,text) in fields)
        {
            if(string.IsNullOrWhiteSpace(text)) continue;
            byte[] bytes=v4 ? Encoding.UTF8.GetBytes(text.Trim()) : Encoding.Unicode.GetBytes(text.Trim());
            byte[] frame=new byte[10];
            Encoding.ASCII.GetBytes(key).CopyTo(frame,0);
            WriteSize(frame.AsSpan(4,4),bytes.Length+(v4?1:3),v4);
            frames.Write(frame);
            if(v4) frames.WriteByte(3); else frames.Write([1,255,254]);
            frames.Write(bytes);
        }
        WriteSize(header.AsSpan(6,4),(int)frames.Length,true);
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { output.Write(header);frames.WriteTo(output);input.CopyTo(output); }
            File.Move(temp,destination,false);
        }
        finally { File.Delete(temp); }
    }
}

internal sealed record Cover(string Caption,Uri Image)
{
    private static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(25)};
    internal static bool IsCover(Uri url) => url.Scheme=="https" && url.IsDefaultPort &&
        url.Host.EndsWith(".mzstatic.com",StringComparison.OrdinalIgnoreCase) && url.UserInfo.Length==0;
    private static async Task<byte[]> Fetch(Uri url,int limit,CancellationToken token)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response=await Client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(limit,timeout.Token);
        return await response.Content.ReadAsByteArrayAsync(timeout.Token);
    }
    internal static async Task<Cover[]> Search(string term,CancellationToken token)
    {
        var uri=new Uri("https://itunes.apple.com/search?entity=album&limit=12&term="+Uri.EscapeDataString(term));
        using var doc=JsonDocument.Parse(await Fetch(uri,1500000,token));
        var rows=new List<Cover>();
        foreach(var item in doc.RootElement.GetProperty("results").EnumerateArray())
        {
            if(!item.TryGetProperty("artworkUrl100",out var art) ||
                !Uri.TryCreate(art.GetString()?.Replace("100x100bb","600x600bb"),UriKind.Absolute,out var image) || !IsCover(image)) continue;
            rows.Add(new(item.GetProperty("artistName").GetString()+"  ·  "+item.GetProperty("collectionName").GetString(),image));
        }
        return rows.ToArray();
    }
    internal async Task<byte[]> Download(CancellationToken token)
    {
        if(!IsCover(Image)) throw new InvalidDataException();
        var bytes=await Fetch(Image,5000000,token);
        if(bytes.Length<4 || bytes[0]!=255 || bytes[1]!=216) throw new InvalidDataException("No JPEG cover returned.");
        return bytes;
    }
}
