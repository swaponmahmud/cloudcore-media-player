using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace CloudCoreMediaPlayer;

// Classic Winamp archives are zip files. Only decode known, bounded BMP sprites in
// memory. No file from the archive is unpacked, run or used as a destination path.
internal sealed class WinampArchive
{
    private readonly Dictionary<string, BitmapSource> _sprites = new(StringComparer.OrdinalIgnoreCase);
    internal const int MaxBytes = 8*1024*1024;
    internal static WinampArchive Read(byte[] data)
    {
        if (data.Length > MaxBytes) throw new InvalidDataException();
        using var zip = new ZipArchive(new MemoryStream(data,false),ZipArchiveMode.Read);
        var skin = new WinampArchive();
        if (zip.Entries.Count > 256) throw new InvalidDataException();
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            var name = entry.Name.ToLowerInvariant();
            if (name is not ("main.bmp" or "cbuttons.bmp" or "posbar.bmp" or "volume.bmp" or "titlebar.bmp" or "shufrep.bmp")) continue;
            if (skin._sprites.ContainsKey(name) || entry.Length < 54 || entry.Length > 2*1024*1024 ||
                (total += entry.Length) > MaxBytes) throw new InvalidDataException();
            var bytes = new byte[(int)entry.Length];
            using var input = entry.Open();
            input.ReadExactly(bytes);
            int Value(int offset) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset,4));
            if (input.ReadByte()!=-1 || bytes[0]!='B' || bytes[1]!='M' || Value(14)<40 ||
                Value(18) is <1 or >1024 || Value(22) is <1 or >1024 || Value(30)!=0)
                throw new InvalidDataException();
            using var stream = new MemoryStream(bytes,false);
            BitmapSource image = new BmpBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.OnLoad).Frames[0];
            image.Freeze();
            skin._sprites.Add(name,image);
        }
        if (skin.Crop("main",0,0,275,116)==null) throw new InvalidDataException("Expected a 275 × 116 main.bmp.");
        return skin;
    }

    internal static byte[] Bytes(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > MaxBytes) throw new InvalidDataException();
        var data = new byte[(int)file.Length];
        file.ReadExactly(data);
        return data;
    }

    internal BitmapSource? Crop(string key,int x,int y,int width,int height)
    {
        if (!_sprites.TryGetValue(key+".bmp",out var image) || image.PixelWidth < x+width || image.PixelHeight < y+height) return null;
        var piece = new CroppedBitmap(image,new Int32Rect(x,y,width,height));
        piece.Freeze();
        return piece;
    }
}

internal sealed class ArchiveDeck : Canvas
{
    private readonly List<Action<DeckState>> _refresh = [];
    private readonly Action<string,double> _send;
    internal ArchiveDeck(WinampArchive skin,Action<string,double> send)
    {
        _send=send;
        Width=275;
        Height=116;
        ClipToBounds=true;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.NearestNeighbor);
        T Place<T>(T element,double x,double y,double w,double h) where T:FrameworkElement
        {
            SetLeft(element,x); SetTop(element,y);
            element.Width=w; element.Height=h;
            Children.Add(element);
            return element;
        }
        Image Sprite(ImageSource? source,double x,double y,double w,double h) =>
            Place(new Image { Source=source, Stretch=Stretch.Fill, IsHitTestVisible=false },x,y,w,h);
        TextBlock Label(string text,double x,double y,double w,double h,double size) =>
            Place(new TextBlock { Text=text, Foreground=Brushes.LawnGreen, FontFamily=new("Consolas"),
                Background=Brushes.Black, FontSize=size, TextAlignment=TextAlignment.Center, IsHitTestVisible=false,
                TextTrimming=TextTrimming.CharacterEllipsis },x,y,w,h);
        Border Hit(string name,double x,double y,double w,double h)
        {
            var b=Place(new Border { Background=Brushes.Transparent, ToolTip=name, Cursor=Cursors.Hand },x,y,w,h);
            WindowChrome.SetIsHitTestVisibleInChrome(b,true);
            AutomationProperties.SetName(b,name);
            b.MouseEnter+=(_,_)=>b.Background=PlayerSkin.Paint("#36FFFFFF");
            b.MouseLeave+=(_,_)=>b.Background=Brushes.Transparent;
            return b;
        }
        void Button(string id,string name,double x,double y,double w,double h)
        {
            var b=Hit(name,x,y,w,h);
            b.MouseLeftButtonDown+=(_,e)=>{e.Handled=true; b.CaptureMouse();};
            b.MouseLeftButtonUp+=(_,e)=>{
                e.Handled=true;
                if (!b.IsMouseCaptured) return;
                b.ReleaseMouseCapture();
                if (b.IsMouseOver) Activate(id);
            };
        }
        Sprite(skin.Crop("main",0,0,275,116),0,0,275,116);
        if (skin.Crop("titlebar",0,0,275,14) is {} title) Sprite(title,0,0,275,14);
        else
        {
            Label("≡",6,3,10,9,7);
            Label("CC PLAYER",98,3,79,9,7);
            Label("−",243,3,9,9,7);
            Label("×",263,3,9,9,7);
        }
        Button("options","Menu",3,0,15,14);
        Button("minimize","Minimize",241,0,12,14);
        Button("close","Close",262,0,13,14);
        Button("about","About CC Player",96,2,81,11);
        var clock=Label("00:00",29,25,70,16,13);
        var track=Label("CC Player",111,24,154,12,8);
        var rate=Label("",111,42,25,10,7);
        var khz=Label("",155,42,18,10,7);
        var mode=Label("",18,44,76,10,7);
        _refresh.Add(s=>{
            track.Text=s.Status.Length>0?s.Status:s.Title;
            clock.Text=s.Elapsed;
            rate.Text=s.Bitrate.Split(' ')[0];
            khz.Text=s.Rate.Split(' ')[0];
            mode.Text=s.Playing?"PLAYING":s.Active?"PAUSED":"CC PLAYER";
        });
        Button("list","Playlist",111,24,154,12);
        Button("mute","Mute",18,44,76,10);
        string[] ids=["prev","play","pause","stop","next","open"];
        string[] glyph=["|◀","▶","Ⅱ","■","▶|","⏏"];
        int[] offsets=[0,23,46,69,92,114];
        for(int i=0;i<6;i++)
        {
            int dx=offsets[i], x=14+dx+(i==5?8:0), w=i<4?23:22, y=i==5?89:88, h=i==5?16:18;
            if (skin.Crop("cbuttons",dx,0,w,h) is {} normal) Sprite(normal,x,y,w,h);
            else Label(glyph[i],x,y,w,h,11).FontFamily=new("Segoe UI Symbol");
            Button(ids[i],new[]{"Previous","Play","Pause","Stop","Next","Open files"}[i],x,y,w,h);
        }
        void Toggle(string id,string tip,string text,int x,int y,int w,int sx,int sy,Func<DeckState,bool> on)
        {
            var inactive=skin.Crop("shufrep",sx,sy,w,12);
            var active=skin.Crop("shufrep",sx,sy+(sy==0?30:12),w,12);
            if(inactive!=null)
            {
                var sprite=Sprite(inactive,x,y,w,12);
                _refresh.Add(s=>sprite.Source=on(s)?active??inactive:inactive);
            }
            else Label(text,x,y,w,12,7);
            Button(id,tip,x,y,w,12);
        }
        Toggle("shuffle","Shuffle","SHUFFLE",164,89,47,28,0,s=>s.Shuffle);
        Toggle("repeat","Repeat","REP",210,89,28,0,0,s=>s.Repeat!=0);
        Toggle("eq","Equalizer","EQ",219,58,23,0,61,s=>s.EqEnabled);
        Toggle("list","Playlist","PL",242,58,23,23,61,_=>false);
        Button("settings","Settings",244,86,25,23);
        void Slider(bool volume,int x,int y,int w,int h,int thumbWidth)
        {
            var tracks=Enumerable.Range(0,volume?28:1).Select(i=>skin.Crop(volume?"volume":"posbar",0,i*15,w,h)).ToArray();
            var lane=Sprite(tracks[0],x,y,w,h);
            if(tracks[0]==null) Place(new Border{Background=Brushes.Black},x,y+4,w,4);
            var grip=volume?skin.Crop("volume",15,422,14,11):skin.Crop("posbar",248,0,29,10);
            FrameworkElement thumb=grip!=null?Sprite(grip,x,y,thumbWidth,h):Place(new Border{Background=Brushes.Silver},x,y,thumbWidth,h);
            var target=Hit(volume?"Volume":"Seek",x,y,w,h);
            int span=w-thumbWidth;
            void Set(double fraction)
            {
                fraction=Math.Clamp(fraction,0,1);
                SetLeft(thumb,x+fraction*span);
                lane.Source=tracks[(int)Math.Round(fraction*(tracks.Length-1))]??tracks[0];
            }
            void Move(MouseEventArgs e,bool done)
            {
                var fraction=Math.Clamp((e.GetPosition(target).X-thumbWidth/2d)/span,0,1);
                Set(fraction);
                if(volume||done) _send(volume?"volume":"seek",fraction);
            }
            target.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;target.CaptureMouse();Move(e,false);};
            target.MouseMove+=(_,e)=>{if(target.IsMouseCaptured) Move(e,false);};
            target.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;if(target.IsMouseCaptured){Move(e,true);target.ReleaseMouseCapture();}};
            _refresh.Add(s=>{if(!target.IsMouseCaptured) Set(volume?s.Muted?0:s.Volume:s.Progress);});
        }
        Slider(false,16,72,248,10,29);
        Slider(true,107,57,68,13,14);
        Update(new());
    }
    internal void Activate(string command) => _send(command,0);
    internal void Update(DeckState state) { foreach(var render in _refresh) render(state); }
}
