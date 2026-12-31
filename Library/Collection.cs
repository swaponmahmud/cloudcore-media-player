using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal sealed record EpisodeRule(int Intro,int Outro)
{
    internal bool Fits(long ms) => Intro is >=0 and <=3600 && Outro is >=0 and <=3600 &&
        (Intro + Outro) * 1000L + 5000 < ms;
}

internal sealed record Listening(int Count,DateTime Last,bool Starred)
{
    internal static void Record(Dictionary<string,Listening> history,string path)
    {
        var prior = history.GetValueOrDefault(path);
        history[path] = new(Math.Min(1000000,prior?.Count ?? 0)+1, DateTime.UtcNow, prior?.Starred ?? false);
        if(history.Count>5000)
            history.Remove(history.OrderBy(p=>p.Value.Starred).ThenBy(p=>p.Value.Last).First().Key);
    }

    internal static string[] Mix(Dictionary<string,Listening> history,bool discovery) =>
        history.Where(p=>p.Value.Count>0 || p.Value.Starred)
            .OrderByDescending(p=>p.Value.Starred).ThenBy(p=>discovery ? p.Value.Count : -p.Value.Count)
            .ThenBy(p=>p.Value.Last).Select(p=>p.Key).Take(200).ToArray();

    internal static async Task<List<string[]>> FindDuplicates(string folder, CancellationToken token)
    {
        var groups=new Dictionary<long,List<string>>();
        var settings=new EnumerationOptions {RecurseSubdirectories=true, IgnoreInaccessible=true,
            AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System};
        int count=0;
        foreach(var file in new DirectoryInfo(folder).EnumerateFiles("*",settings))
        {
            token.ThrowIfCancellationRequested();
            if(!MediaFiles.IsAudioFile(file.FullName) || file.Length==0) continue;
            if(++count>100000) throw new InvalidDataException("Select a folder with fewer than 100,000 songs.");
            if(!groups.TryGetValue(file.Length,out var list)) groups[file.Length]=list=[];
            list.Add(file.FullName);
        }
        var result=new List<string[]>();
        foreach(var group in groups.Values.Where(g=>g.Count>1))
        {
            var hashes=new Dictionary<string,List<string>>();
            foreach(var path in group)
            {
                token.ThrowIfCancellationRequested();
                await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
                var hash=Convert.ToHexString(await SHA256.HashDataAsync(file,token).ConfigureAwait(false));
                if(!hashes.TryGetValue(hash,out var items)) hashes[hash]=items=[];
                items.Add(path);
            }
            result.AddRange(hashes.Values.Where(g=>g.Count>1).Select(g=>g.ToArray()));
        }
        return result;
    }
}

internal sealed record InterruptedTrack(string Path,long Position)
{
    internal static InterruptedTrack? Consume(string file)
    {
        try
        {
            if(!File.Exists(file)) return null;
            using(var stream=File.OpenRead(file))
            {
                if(stream.Length>160000) return null;
                var track=JsonSerializer.Deserialize<InterruptedTrack>(stream);
                if(track==null || track.Position<0 || !PlayerData.Local(track.Path)) return null;
                return track;
            }
        }
        catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException) {return null;}
        finally { try { File.Delete(file); } catch(Exception e) when(e is IOException or UnauthorizedAccessException) { } }
    }

    internal static void Write(string file,byte[] payload,bool replace=true)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllBytes(temp,payload); File.Move(temp,file,replace); }
        finally { File.Delete(temp); }
    }
}

// The vault protects the list of local paths only. Source media are never encrypted or moved.
internal static class ProtectedList
{
    internal static bool Accepts(string code) => code.Length is >=6 and <=16 && code.All(char.IsAsciiDigit);
    private static byte[] Derive(string code, ReadOnlySpan<byte> salt)
    {
        if(!Accepts(code)) throw new ArgumentException("Use 6 to 16 digits.");
        return Rfc2898DeriveBytes.Pbkdf2(code,salt,600000,HashAlgorithmName.SHA256,32);
    }
    internal static void Save(string path,string code,IEnumerable<string> files,bool replace)
    {
        byte[] data=JsonSerializer.SerializeToUtf8Bytes(files.Where(PlayerData.Local).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        if(data.Length>8*1024*1024) throw new InvalidDataException("This list is full.");
        var packet=new byte[48+data.Length];
        "CCL1"u8.CopyTo(packet);
        RandomNumberGenerator.Fill(packet.AsSpan(4,28));
        var key=Derive(code,packet.AsSpan(4,16));
        try
        {
            using var cipher=new AesGcm(key,16);
            cipher.Encrypt(packet.AsSpan(20,12),data,packet.AsSpan(48),packet.AsSpan(32,16),packet.AsSpan(0,4));
            InterruptedTrack.Write(path,packet,replace);
        }
        finally { CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(data); }
    }
    internal static string[] Read(string path,string code)
    {
        using var file=File.OpenRead(path);
        if(file.Length is <48 or >8388656) throw new InvalidDataException();
        var packet=new byte[(int)file.Length];
        file.ReadExactly(packet);
        if(!packet.AsSpan(0,4).SequenceEqual("CCL1"u8)) throw new InvalidDataException();
        var plain=new byte[packet.Length-48];
        var key=Derive(code,packet.AsSpan(4,16));
        try
        {
            using var cipher=new AesGcm(key,16);
            cipher.Decrypt(packet.AsSpan(20,12),packet.AsSpan(48),packet.AsSpan(32,16),plain,packet.AsSpan(0,4));
            return (JsonSerializer.Deserialize<string[]>(plain)??[]).Where(PlayerData.Local).ToArray();
        }
        finally { CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(plain); }
    }
}
