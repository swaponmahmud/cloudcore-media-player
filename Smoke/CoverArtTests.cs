using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private sealed class CoverFixture(byte[] jpeg) : HttpMessageHandler
    {
        internal static readonly Guid Release=Guid.Parse("11111111-2222-3333-4444-555555555555");
        internal readonly List<Uri> Requests=[];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Uri address=request.RequestUri!;
            Requests.Add(address);
            if (Requests.Count==1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content=new StringContent("""
                    {"recordings":[{"title":"Fixture","artist-credit":[{"name":"Wrong artist"}],"releases":[{"id":"00000000-0000-0000-0000-000000000000"}]},
                    {"title":"Fixture","artist-credit":[{"artist":{"name":"Tester"}}],"releases":[{"id":"11111111-2222-3333-4444-555555555555","status":"Official"}]}]}
                    """,Encoding.UTF8,"application/json")
                });
            if (Requests.Count==2)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
                {
                    Headers={Location=new Uri($"https://archive.org/download/mbid-{Release}/mbid-{Release}-111-500.jpg")}
                });
            var content=new ByteArrayContent(jpeg);
            content.Headers.ContentType=new MediaTypeHeaderValue("image/jpeg");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=content});
        }
    }

    private static void TestCovers(string dir)
    {
        var root=Directory.CreateDirectory(Path.Combine(dir,"cover-tests")).FullName;
        static byte[] Jpeg(int width)
        {
            var pixels=new byte[width*32*3];
            for(int i=0;i<width*32;i++)
            {
                pixels[i*3]=(byte)(80+160*(i%width)/width);
                pixels[i*3+1]=(byte)(40+200*(i/width)/32);
                pixels[i*3+2]=(byte)(230-150*(i%width)/width);
            }
            var bitmap=BitmapSource.Create(width,32,96,96,PixelFormats.Bgr24,null,pixels,width*3);
            var encoder=new JpegBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream=new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        static byte[] N(int size)
        {
            var buffer=new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(buffer,size);
            return buffer;
        }
        static byte[] Box(string key,byte[] body) => [..N(body.Length+8),..Encoding.ASCII.GetBytes(key),..body];
        byte[] jpeg=Jpeg(32);
        byte[] frame=[0,.."image/jpeg"u8,0,3,0,..jpeg];
        byte[] data=[.."APIC"u8,..N(frame.Length),0,0,..frame];
        string mp3=Path.Combine(root,"example.mp3");
        File.WriteAllBytes(mp3,[.."ID3"u8,3,0,0,0,0,(byte)(data.Length>>7),(byte)(data.Length&127),..data]);
        Check(CoverArtLocal.Find(mp3,default) is {PixelWidth:32,IsFrozen:true},"read embedded ID3 album art without keeping a file handle");
        var flac=Path.Combine(root,"example.flac");
        byte[] block=[..N(3),..N(10),.."image/jpeg"u8,..N(0),..new byte[16],..N(jpeg.Length),..jpeg];
        File.WriteAllBytes(flac,[.."fLaC"u8,..N(block.Length|0x06000000),..block]);
        string mp4=Path.Combine(root,"example.m4a");
        byte[] atom=Box("data",[..new byte[8],..jpeg]);
        foreach (string name in new[]{"covr","ilst","meta","udta","moov"})
            atom=Box(name,name=="meta"?[..new byte[4],..atom]:atom);
        File.WriteAllBytes(mp4,[..Box("ftyp",new byte[8]),..atom]);
        Check(CoverArtLocal.Find(flac,default)?.PixelHeight==32 && CoverArtLocal.Find(mp4,default)?.PixelHeight==32,
            "read FLAC and M4A cover fields and skip audio payloads");
        File.WriteAllBytes(Path.Combine(root,"cover.jpg"),Jpeg(48));
        Check(CoverArtLocal.Find(mp3,default)?.PixelWidth==48 && CoverArtLocal.Decode(new byte[900])==null,
            "local folder cover wins and malformed artwork is rejected");
        var id=CoverFixture.Release;
        Check(!CoverArtService.AllowedImage(new Uri($"https://archive.org.example/mbid-{id}/mbid-{id}-1.jpg"),id) &&
            !CoverArtService.AllowedImage(new Uri($"http://archive.org/mbid-{id}/mbid-{id}-1.jpg"),id) &&
            !CoverArtService.AllowedImage(new Uri($"https://archive.org/mbid-{id}/mbid-{id}-1.mp3"),id) &&
            !CoverArtService.Permitted(true,true,true,false) && !CoverArtService.Permitted(false,false,false,false) &&
            CoverArtService.Permitted(false,true,false,false),"cover privacy, consent and redirect filters");
        var fixture=new CoverFixture(jpeg);
        using var http=new HttpClient(fixture);
        var api=new CoverArtService(http);
        string path=CoverArtService.Cache(mp3,root);
        var song=new Song(mp3,"Fixture","Tester","No album upload","",1);
        var result=Task.Run(()=>api.Download(song,path,default)).GetAwaiter().GetResult();
        Check(result?.IsFrozen==true && CoverArtLocal.Read(path)?.PixelWidth==32 && fixture.Requests.Count==3 &&
            fixture.Requests[0].Host=="musicbrainz.org" && !fixture.Requests[0].Query.Contains("example") &&
            !fixture.Requests[0].Query.Contains("album") && fixture.Requests[1].AbsolutePath==$"/release/{id}/front-500" &&
            !Directory.EnumerateFiles(Path.GetDirectoryName(path)!,"*.tmp").Any(),
            "metadata-only cover lookup selects an exact match, follows a scoped image redirect and caches atomically");

        var state=new DeckState {Active=true, Artwork=result};
        bool cleared=true;
        foreach(string skin in new[]{"ultra","jukebox","jet","aimp","nokia","walkman","sony"})
        {
            var deck=DeckState.Create(skin,(_,_)=>{});
            state.Draw(deck);
            var cover=deck.Children.OfType<Image>().Single(i=>ReferenceEquals(i.Source,result));
            new DeckState().Draw(deck);
            cleared &= cover.Source==null;
        }
        Check(cleared,"show and clear artwork in seven classic music skins");
        MediaSamples.Create(root);
        var home=new MainWindow(true) {ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,
            Left=-5000,Top=-5000};
        try
        {
            home.Show();
            home.PreviewSkins(new("modern","modern"));
            home.Import([Path.Combine(root,"sample.wav")],true);
            WaitFor(()=>home.AudioBadge.Parent is Border {Background:ImageBrush});
            Render(home,"modern-cover");
            home.SkinCommand("stop");
            Check(home.AudioBadge.Visibility==Visibility.Visible && home.AudioBadge.Parent is Border {Background:not ImageBrush},
                "modern playback displays the local cover then restores the badge on stop");
        }
        finally { home.Close(); }
    }
}
