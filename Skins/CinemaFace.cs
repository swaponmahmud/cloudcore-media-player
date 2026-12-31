using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

// Artwork occupies only the idle picture area. The window, menus and transport
// are separate, usable controls and stay in place when LibVLC takes the stage.
public sealed partial class CinemaFace : FrameworkElement
{
    private static readonly Dictionary<string, DrawingGroup> Artwork = [];
    private string _id = "";
    public string SkinId
    {
        get => _id;
        set { if (_id != value) { _id = value; InvalidateVisual(); } }
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 1 || ActualHeight < 1 || _id.Length == 0) return;
        if (_id is "wmp10" or "wmp11" or "wmp12" or "kmp" or "gom" or "real")
        {
            DrawLegacy(dc);
            return;
        }
        if (!Artwork.TryGetValue(_id, out var group))
        {
            group = new DrawingGroup();
            using (var g = group.Open())
            {
                g.PushClip(new RectangleGeometry(new Rect(0,0,1300,746)));
                if (_id == "dvd") Dvd(g);
                else if (_id == "classic") Classic(g);
                else Divx(g);
                g.Pop();
            }
            group.Freeze();
            Artwork.Add(_id,group);
        }
        dc.DrawRectangle(Brushes.Black,null,new Rect(RenderSize));
        double sx = ActualWidth/1300, sy = ActualHeight/746;
        if (_id == "divx") sx = sy = Math.Min(sx,sy);
        dc.PushTransform(new TranslateTransform((ActualWidth-1300*sx)/2,(ActualHeight-746*sy)/2));
        dc.PushTransform(new ScaleTransform(sx,sy));
        dc.DrawDrawing(group);
        dc.Pop(); dc.Pop();
    }

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString("#"+hex);
    static SolidColorBrush B(string hex) => new(C(hex));
    static LinearGradientBrush G(params string[] colors)
    {
        var b = new LinearGradientBrush { StartPoint = new(0,0), EndPoint = new(0,1) };
        for (int i=0;i<colors.Length;i++) b.GradientStops.Add(new(C(colors[i]),i/(double)(colors.Length-1)));
        return b;
    }
    static void Light(DrawingContext g,double x,double y,double w,double h,string color)
    {
        Color c = C(color);
        var fill = new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B));
        g.DrawEllipse(fill,null,new(x,y),w,h);
    }
    static FormattedText Lettering(string text,string family,double size,Brush ink, bool bold=true)
        => new(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily(family),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),size,ink,1);
    static void Print(DrawingContext g, string text,double x,double y,double size,string color,double max=2000,string family="Arial",bool bold=true)
    {
        var t=Lettering(text,family,size,B(color),bold);
        double scale = Math.Min(1,max/t.Width);
        g.PushTransform(new TranslateTransform(x,y));
        g.PushTransform(new ScaleTransform(scale,1));
        g.DrawText(t,new(0,0));
        g.Pop(); g.Pop();
    }
    static void Classic(DrawingContext g)
    {
        g.DrawRectangle(G("38111D","AD334A","F09792","88263C","450F20"),null,new(0,0,1300,746));
        Light(g,676,369,710,462,"FFFF8379");
        Light(g,674,363,349,340,"FFFFCFBD");
        Light(g,683,378,204,230,"F6FFFFFF");
        Light(g,550,669,251,503,"64FA022C");
        Light(g,992,445,361,330,"4DF42E4E");
        var random = new Random(418);
        for (int i=0;i<100;i++)
        {
            double a=random.NextDouble()*Math.Tau;
            var p=new Point(679+Math.Cos(a)*899,367+Math.Sin(a)*879);
            var b=new LinearGradientBrush(C("0AFFF2CB"),C("00FFB58C"),new(.5,.5),new(1,1));
            g.DrawLine(new(b,random.Next(2,12)),new(681,369),p);
        }
        void Beam(string shape,string color)
        {
            var geometry = Geometry.Parse(shape);
            foreach (var (width,alpha) in new[]{(101,"08"),(46,"17"),(20,"28"),(8,"6A"),(3,"B2")})
                g.DrawGeometry(null,new Pen(B(alpha+color),width),geometry);
        }
        Beam("M-12,264 C146,264 307,343 465,338 S620,358 695,375 Q839,421 1022,435 T1311,476","FFE4D2");
        Beam("M523,760 Q548,669 621,536 T686,360 Q708,303 755,187 L789,-21","FFF6E4");
        Beam("M696,372 Q925,352 1088,295 T1350,208","FF9083");
        Light(g,683,373,145,115,"BFFFFFFF");
    }
    internal static readonly Geometry Mark = Geometry.Parse(
        "M0,7 H46 Q63,7 63,23 V31 Q63,46 46,46 H0 Z M11,16 V37 H45 Q52,37 52,30 V23 Q52,16 45,16 Z "+
        "M70,14 H81 V46 H70 Z M84,14 H98 L114,36 131,14 H143 L120,46 H108 Z "+
        "M143,14 L154,14 164,23 200,0 174,29 197,46 H180 L164,35 127,55 154,29 Z");
    static void Divx(DrawingContext g)
    {
        g.DrawRectangle(Brushes.Black,null,new Rect(0,0,1300,746));
        g.PushTransform(new TranslateTransform(340,294));
        g.PushTransform(new ScaleTransform(3.06,3.06));
        g.DrawGeometry(Brushes.White,null,Mark);
        Print(g,"\u00AE",180,18,13,"FFFFFF");
        g.Pop();g.Pop();
    }

    static void Dvd(DrawingContext g)
    {
        g.DrawRectangle(G("071326","143358","286799","A0CFF1","25537D","092443","030A18","020711","020713"),null,new(0,0,1300,746));
        Light(g,867,246,525,320,"FFA0E3FF");
        Light(g,880,259,252,150,"FFFFFFFF");
        Light(g,301,266,471,261,"88000820");
        var random = new Random(11);
        for (int i = 0; i < 1800; i++)
        {
            double angle=random.NextDouble()*Math.Tau;
            double x=Math.Cos(angle), y=Math.Sin(angle)*.62;
            double length=random.Next(83,1121);
            var p = new Point(879+x*length,272+y*length);
            double n=i%3==0 ? random.Next(20,320):random.Next(1,12);
            var from=new Point(p.X+x*n,p.Y+y*n);
            var brush=new LinearGradientBrush(Color.FromArgb((byte)random.Next(4,61),171,229,255),C("008FCFFF"),p,from)
                { MappingMode=BrushMappingMode.Absolute };
            g.DrawLine(new(brush,i%5==0?random.Next(1,6):.9),p,from);
            if(i%19==0) Light(g,p.X,p.Y,random.Next(2,17),random.Next(2,9),"639FE4FF");
        }
        g.DrawRectangle(G("36A5DBFF","75DBF7FF","9907203A","240F3A61","14041F43"),null,new(0,271,1300,143));
        for(int i=0;i<60;i++)
        {
            double x=random.Next(-900,2500);
            g.DrawLine(new(B(i%2==0?"16DCFBFF":"2200153B"),random.Next(1,9)),new(880,281),new(x,415));
        }
        Light(g,875,286,712,66,"EAEAFBFF");
        Light(g,882,251,170,126,"FFFFFFFF");
        // Perspective-compressed glyph outlines with a reflected floor.
        var letters=Lettering("PowerDVD","Arial",270,Brushes.White).BuildGeometry(new(0,0)).GetFlattenedPathGeometry(.28,ToleranceType.Absolute);
        var bounds=letters.Bounds;
        var title=new PathGeometry();
        Point Map(Point pt)
        {
            double u=(pt.X-bounds.X)/bounds.Width, v=(pt.Y-bounds.Y)/bounds.Height;
            double t=u*2.66/(1+1.66*u);
            return new(76+725*t,66+144*t+(296-203*t)*v);
        }
        foreach(var figure in letters.Figures)
        {
            var f=new PathFigure { StartPoint=Map(figure.StartPoint),IsClosed=true };
            foreach(var seg in figure.Segments)
                if(seg is PolyLineSegment poly) f.Segments.Add(new PolyLineSegment(poly.Points.Select(Map),true));
                else if(seg is LineSegment line) f.Segments.Add(new LineSegment(Map(line.Point),true));
            title.Figures.Add(f);
        }
        g.PushTransform(new MatrixTransform(1,-.146,0,-1,0,746));
        g.DrawGeometry(G("00CCE9FF","1FB6C7ED","77DDF4FF"),null,title);
        g.Pop();
        for(int i=11;i>0;i--)
        {
            g.PushTransform(new TranslateTransform(-i,i*.25));
            g.DrawGeometry(B(i>8?"57667A":"081429"),null,title);g.Pop();
        }
        g.DrawGeometry(G("FFFFFF","FFFFFF","F5F7FB","C4C8D2","FFFFFF","DEE6F3"),new(B("DFE2E8"),1),title);
        Print(g,"11",971,184,138,"102747",144);
        Print(g,"11",965,181,138,"FFFFFF",144);
        g.DrawRectangle(new LinearGradientBrush(C("00041224"),C("AC020617"),0),null,new(495,340,798,141));
        Print(g,"Cloud Core Media Player for PC",801,363,27,"071128",466);
        Print(g,"Cloud Core Media Player for PC",799,361,27,"FFFFFF",466);
        Print(g,"The Universal Player",718,410,30,"FFF100");
        Print(g,"Video, music and playlists in CC Player",718,447,23,"FFE928",549,"Arial",false);
        g.DrawEllipse(G("D0D0D7","FFFFFF","ACACB6"),new(B("334356"),3),new(1173,-2),113,73);
        Print(g,"CyberLink",1102,10,28,"131313",148,"Arial Black");
        g.DrawGeometry(null,new Pen(B("D01923"),4),Geometry.Parse("M1153,43 Q1259,56 1235,33"));
        g.DrawRectangle(G("F8F9FB","A7AAB1"),null,new(11,631,235,50));
        Print(g,"CC PLAYER",23,640,29,"19191E",193,"Arial Black");
        string[] badges=["VIDEO","AUDIO","DOLBY","AAC","MP3","FLAC","H.264","HEVC","DTS","AV1","WebM","MKV","MP4","HLS","SRT"];
        for(int i=0;i<badges.Length;i++)
        {
            int x=11+80*i;
            g.DrawRectangle(G("C4C5CB","8A8C93"),null,new(x,687,75,48));
            var t=Lettering(badges[i],"Arial",15,B(i==1?"106631":i==7?"17496B":"16181E"));
            g.DrawText(t,new(x+(75-t.Width)/2,703));
        }
    }
}
