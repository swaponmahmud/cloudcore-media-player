using System.Buffers.Binary;
using System.IO;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

// Only read bytes inside known, length-delimited image fields. Embedded URLs are never opened.
internal static class CoverArtLocal
{
    private const int MaxFile = 8 * 1024 * 1024;
    private const int MaxTag = 16 * 1024 * 1024;
    private static bool Unavailable(Exception e) => e is IOException or InvalidDataException or UnauthorizedAccessException or
        NotSupportedException or ArgumentException or FormatException or InvalidOperationException or
        System.Runtime.InteropServices.COMException or OverflowException;

    internal static BitmapSource? Decode(byte[] bytes)
    {
        ReadOnlySpan<byte> jpeg = [0xff,0xd8,0xff];
        ReadOnlySpan<byte> png = [137,80,78,71,13,10,26,10];
        if (bytes.Length is < 16 or > MaxFile ||
            !(bytes.AsSpan().StartsWith(jpeg) || bytes.AsSpan().StartsWith(png)))
            return null;
        try
        {
            using var stream = new MemoryStream(bytes, writable:false);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.None).Frames[0];
            int w = frame.PixelWidth, h = frame.PixelHeight;
            if (w < 1 || h < 1 || (long)w*h > 40_000_000 || w > 4L*h || h > 4L*w) return null;
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.DecodePixelWidth = Math.Min(640,w);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (Unavailable(ex)) { return null; }
    }

    internal static BitmapSource? Read(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length is < 16 or > MaxFile || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return null;
            using var input = file.OpenRead();
            return Decode(Bytes(input,(int)file.Length));
        }
        catch (Exception e) when (Unavailable(e)) { return null; }
    }

    internal static BitmapSource? Find(string path, CancellationToken token)
    {
        if (!MediaFiles.IsLocalPath(path) || !MediaFiles.IsAudioFile(path)) return null;
        token.ThrowIfCancellationRequested();
        var folder = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        foreach (var name in new[]{ stem, "cover","folder","front" })
            foreach (var ext in new[]{ ".jpg",".jpeg",".png" })
            {
                token.ThrowIfCancellationRequested();
                if (Read(Path.Combine(folder,name+ext)) is { } image) return image;
            }
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return null;
            using var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            Span<byte> head=stackalloc byte[10];
            file.ReadExactly(head);
            if (head[..3].SequenceEqual("ID3"u8) && head[3] is 3 or 4 && head[5]==0)
            {
                int size = Size(head[6..],true);
                if (size is > 0 and <= MaxTag && size <= file.Length-10)
                    return Id3(Bytes(file,size), head[3]==4, token);
            }
            if (head[..4].SequenceEqual("fLaC"u8))
            {
                file.Position=4;
                return Flac(file,token);
            }
            if (head[4..8].SequenceEqual("ftyp"u8))
            {
                file.Position=0;
                int budget=4096;
                return Mp4(file,file.Length,0,ref budget,token);
            }
        }
        catch (Exception e) when (Unavailable(e)) { }
        return null;
    }

    private static byte[] Bytes(Stream stream,int size)
    {
        var bytes = new byte[size];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static int Size(ReadOnlySpan<byte> data,bool sync=false)
    {
        if (!sync) return BinaryPrimitives.ReadInt32BigEndian(data);
        int size=0;
        foreach (byte b in data)
        {
            if (b >= 128) return -1;
            size=(size<<7)|b;
        }
        return size;
    }

    private static BitmapSource? Id3(ReadOnlySpan<byte> body,bool sync,CancellationToken token)
    {
        for (int count=0; count<4096 && body.Length>=10; count++)
        {
            token.ThrowIfCancellationRequested();
            int length=Size(body[4..8],sync);
            if (length<1 || length>body.Length-10) break;
            if (body[..4].SequenceEqual("APIC"u8) && body[9]==0 && length is > 8 and <= MaxFile)
            {
                var data=body.Slice(10,length);
                int mime=data[1..].IndexOf((byte)0);
                if (mime>0 && mime+3<data.Length && data[mime+2] is 0 or 3)
                {
                    int step=data[0] is 1 or 2 ? 2 : 1;
                    for(int i=mime+3;i+step<=data.Length;i+=step)
                    {
                        if(data[i]!=0 || step==2 && data[i+1]!=0) continue;
                        if (Decode(data[(i+step)..].ToArray()) is { } image) return image;
                        break;
                    }
                }
            }
            body=body[(10+length)..];
        }
        return null;
    }

    private static BitmapSource? Flac(Stream input,CancellationToken token)
    {
        Span<byte> header=stackalloc byte[4];
        for(int i=0; i<128 && input.Position<MaxTag; i++)
        {
            token.ThrowIfCancellationRequested();
            input.ReadExactly(header);
            int len=Size(header)&0xffffff;
            if (len>input.Length-input.Position) break;
            if ((header[0]&127)==6 && len is > 32 and <= MaxFile)
            {
                ReadOnlySpan<byte> data=Bytes(input,len);
                if (Size(data) is not (0 or 3)) return null;
                data=data[4..];
                // MIME type and UTF-8 description are length-prefixed.
                for (int field=0; field<2; field++)
                {
                    int size=Size(data);
                    if (size<0 || size>data.Length-4) return null;
                    data=data[(4+size)..];
                }
                if(data.Length>=20 && Size(data[16..])==data.Length-20) return Decode(data[20..].ToArray());
                return null;
            }
            input.Position+=len;
            if ((header[0]&128)!=0) break;
        }
        return null;
    }

    private static BitmapSource? Mp4(Stream input,long end,int depth,ref int budget,CancellationToken token)
    {
        Span<byte> head=stackalloc byte[8];
        while (end-input.Position>=8 && --budget>0)
        {
            token.ThrowIfCancellationRequested();
            long start=input.Position;
            input.ReadExactly(head);
            long size=BinaryPrimitives.ReadUInt32BigEndian(head);
            uint type=BinaryPrimitives.ReadUInt32BigEndian(head[4..]);
            if(size==1) { input.ReadExactly(head); size=BinaryPrimitives.ReadInt64BigEndian(head); }
            if(size==0) size=end-start;
            if(size<input.Position-start || size>end-start) break;
            long next=start+size;
            if(type==0x64617461 && depth==5) // data inside covr
            {
                long len=next-input.Position-8;
                if(len is > 0 and <= MaxFile) { input.Position+=8; return Decode(Bytes(input,(int)len)); }
            }
            // moov → udta → meta → ilst → covr. Skip mdat by seeking, never buffer audio.
            else if ((depth,type) is (0,0x6d6f6f76) or (1,0x75647461) or (2,0x6d657461) or (3,0x696c7374) or (4,0x636f7672))
            {
                if(depth==2) input.Position+=4;
                if(Mp4(input,next,depth+1,ref budget,token) is { } image) return image;
            }
            input.Position=next;
        }
        return null;
    }
}
