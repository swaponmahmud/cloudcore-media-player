using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestCollection(string dir)
    {
        var folder=Directory.CreateDirectory(Path.Combine(dir,"collection")).FullName;
        string PathFor(string file)=>Path.Combine(folder,file);
        string x=PathFor("title-private.mp3"),y=PathFor("same.mp3"),z=PathFor("other.mp3");
        byte[] audio=[255,251,144,0,1,2,3,4,5,6,7,8,9,10,11];
        File.WriteAllBytes(x,audio);File.WriteAllBytes(y,audio);
        File.WriteAllBytes(z,audio.Reverse().ToArray());
        var groups=Task.Run(()=>Listening.FindDuplicates(folder,default)).GetAwaiter().GetResult();
        Check(groups.Count==1 && groups[0].Length==2 && !groups[0].Contains(z),"duplicate finder compares content at equal lengths");
        var tagged=PathFor("tags.mp3"); var revised=PathFor("new-tags.mp3");
        Mp3Tags.Copy(x,tagged,"Track","Artist","Album","Rock");
        Mp3Tags.Copy(tagged,revised,"গান","Band","Album","Pop");
        var bytes=File.ReadAllBytes(revised);
        Check(bytes.AsSpan().EndsWith(audio) && bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes("গান"))>=0 &&
            bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes("Track"))<0 && File.ReadAllBytes(x).SequenceEqual(audio),
            "ID3v2 replace, Unicode, preserve audio and source");
        try {Mp3Tags.Copy(x,revised,"","","","");throw new InvalidOperationException("tag overwrite");}
        catch(IOException) {Check(File.ReadAllBytes(revised).SequenceEqual(bytes),"tag editor refuses overwriting");}
        Check(Cover.IsCover(new Uri("https://is1-ssl.mzstatic.com/art.jpg")) &&
            !Cover.IsCover(new Uri("http://is1-ssl.mzstatic.com/")) && !Cover.IsCover(new Uri("https://mzstatic.com.example.net/")),
            "restrict artwork to the HTTPS image service");
        var p=new PlayerData {PrivateMode=true,Queue=[x],Recent=[x],LastSelection=x, Decoder="invalid"};
        p.Capture([new MediaItem(y,"")],new MediaItem(y,""));
        Check(p.Queue.Single()==x && p.Recent.Single()==x && p.LastSelection==x,"privacy preserves the previous session");
        p.Rules[folder]=new(12,10);
        Listening.Record(p.Plays,x);Listening.Record(p.Plays,x);Listening.Record(p.Plays,z);
        Check(Listening.Mix(p.Plays,false).First()==x && Listening.Mix(p.Plays,true).First()==z,"smart mix orders by listening history");
        p.Plays[z]=p.Plays[z] with { Starred=true };
        string profile=PathFor("profile.json");
        Check(p.Save(profile),"save v3 profile");
        var loaded=PlayerData.Load(profile);
        Check(loaded.PrivateMode && loaded.Decoder=="any" && Listening.Mix(loaded.Plays,false).First()==z &&
            loaded.Rules[folder].Fits(28000) && !loaded.Rules[folder].Fits(26000),"preference, favorite and intro/outro safeguards");
        var file=PathFor("recovery.json");
        InterruptedTrack.Write(file,JsonSerializer.SerializeToUtf8Bytes(new InterruptedTrack(x,14000)));
        Check(InterruptedTrack.Consume(file)?.Position==14000 && InterruptedTrack.Consume(file)==null,"recovery marker consumed once");
        InterruptedTrack.Write(file,JsonSerializer.SerializeToUtf8Bytes(new InterruptedTrack("https://example.org/live",1)));
        Check(InterruptedTrack.Consume(file)==null,"never auto-open recovery URLs");
        var vault=PathFor("test.ccl");
        Check(!ProtectedList.Accepts("abc123") && !ProtectedList.Accepts("12345") && ProtectedList.Accepts("012349"),"library PIN validation");
        ProtectedList.Save(vault,"012349",[x,x,"https://example.org"],false);
        Check(ProtectedList.Read(vault,"012349").Single()==x &&
              !Encoding.UTF8.GetString(File.ReadAllBytes(vault)).Contains("title-private"),"protected list encrypts and validates local paths");
        try {ProtectedList.Read(vault,"412349");throw new InvalidOperationException("unlocked with wrong PIN");}
        catch(CryptographicException){Check(true,"wrong PIN rejected");}
        var raw=File.ReadAllBytes(vault);raw[^1]^=1;File.WriteAllBytes(vault,raw);
        try {ProtectedList.Read(vault,"012349");throw new InvalidOperationException("tampered list accepted");}
        catch(CryptographicException){Check(true,"modified protected list rejected");}
    }
}
