using System.Windows;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public sealed class Scenery : FrameworkElement
{
    internal static readonly CustomTheme Night = new("#60EDD8","#101A2F","#070D20","#174881");
    internal static readonly CustomTheme Day = new("#1164AB","#F2F8FF","#E8F4FF","#95DCEC");
    internal static readonly CustomTheme Gold = new("#F3C977","#171513","#080808","#573D1D");
    private CustomTheme _palette=Night;
    internal CustomTheme Palette
    {
        get=>_palette;
        set { if (_palette!=value) { _palette=value; InvalidateVisual(); } }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(ActualWidth<1 || ActualHeight<1) return;
        var area=new Rect(RenderSize);
        dc.PushClip(new RectangleGeometry(area));
        dc.DrawRectangle(Palette.CanvasBrush(),null,area);
        Color C(string color,byte alpha=255)
        {
            var c=(Color)ColorConverter.ConvertFromString(color);
            return Color.FromArgb(alpha,c.R,c.G,c.B);
        }
        var accent=Palette.Accent;
        var glow=Palette.Glow;
        var ice=CustomTheme.TextOn(Palette.Backdrop)==Brushes.Black?"#156D9D":"#CAFCFF";
        var w=ActualWidth;var h=ActualHeight;
        bool gold=Palette==Gold;
        bool right=Palette.Alignment=="Right";
        bool centered=Palette.Alignment=="Center";
        var cx=w*(right ? .222 : .778);var cy=h*.49;
        if (right) dc.PushTransform(new ScaleTransform(-1,1,w/2,0));
        void Light(double x,double y,double rx,double ry,string color,byte alpha) =>
            dc.DrawEllipse(new RadialGradientBrush(C(color,alpha),C(color,0)),null,new Point(x,y),rx,ry);
        Light(w*.64,h*.19,w*.53,h*.86,glow,158);
        Light(w*.88,h*.28,w*.32,h*.68,accent,gold?(byte)57:(byte)94);
        Light(w*.47,h*.97,w*.63,h*.39,glow,95);
        dc.PushTransform(new ScaleTransform(w/1100,h/520));
        var glassEdge=new Pen(new SolidColorBrush(C(gold?accent:ice,48)),1);
        var sheet=Geometry.Parse("M-100,540 C336,392 483,542 722,374 S1119,24 1238,51 L1260,640 H-100 Z");
        for(int i=0;i<4;i++)
        {
            dc.PushTransform(new TranslateTransform(0,28*i));
            dc.DrawGeometry(new LinearGradientBrush(C(accent,(byte)(10+9*i)),C(glow,28),40),glassEdge,sheet);
            dc.Pop();
        }
        dc.Pop();
        if (right) dc.Pop();
        // A folded, translucent play ribbon with a cut-out centre and reflected edges.
        if(w>781 && h>184 && !centered)
        {
            double scale=Math.Min(w/1190,h/610);
            dc.PushTransform(new TranslateTransform(cx,cy));
            dc.PushTransform(new ScaleTransform(scale,scale));
            Light(0,189,183,21,accent,50);
            var halo=gold?accent:ice;
            var edge=new LinearGradientBrush(C(halo,194),C(halo,13),43);
            dc.DrawEllipse(new LinearGradientBrush(C(halo,29),C(Palette.Backdrop,128),63),new Pen(edge,1.8),new Point(),184,184);
            dc.DrawEllipse(null,new Pen(new SolidColorBrush(C(halo,47)),1),new Point(),172,172);
            dc.DrawEllipse(new LinearGradientBrush(C(halo,26),C(glow,0),106),new Pen(new SolidColorBrush(C(halo,39)),1),new Point(),163,163);
            var ticks=new Pen(new SolidColorBrush(C(halo,90)),1);
            for(int i=0;i<120;i++)
            {
                var a=i*Math.PI/60;
                double length=i%10==0?9:3;
                Point At(double r)=>new(r*Math.Cos(a),r*Math.Sin(a));
                dc.DrawLine(ticks,At(192),At(192+length));
            }
            Light(0,95,225,125,glow,131);
            var rim=new Pen(new SolidColorBrush(C(halo,160)),1.6);
            void Ribbon(string path,params Color[] colors)
            {
                var brush=new LinearGradientBrush { StartPoint=new(.07,.04),EndPoint=new(.87,.91) };
                for(int i=0;i<colors.Length;i++) brush.GradientStops.Add(new(colors[i],(double)i/(colors.Length-1)));
                dc.DrawGeometry(brush,rim,Geometry.Parse(path));
            }
            Ribbon("M-85,-122 Q-109,-108 -109,-71 L-109,74 Q-109,136 -57,114 L82,38 Q142,2 99,-31 L54,-52 L-48,11 L-48,-65 Q-47,-118 -85,-122 Z",
                C(halo,123),C(accent,190),C(gold?"#99622F":"#488CFE",200),C(glow,192));
            Ribbon("M-109,42 L-109,-83 Q-109,-149 -54,-120 L111,-30 Q143,-11 109,17 Q98,-4 57,-15 L-47,-71 L-47,8 Z",
                C(gold?"#FFEABC":ice,232),C(accent,217),C(gold?"#BA7A2D":"#14C9BF",168),C(halo,124));
            Ribbon("M-109,41 L51,-44 Q94,-62 119,-23 Q145,8 92,31 L-58,114 Q-110,137 -109,74 Q-92,105 -59,82 L43,28 Q83,7 56,-13 L-109,74 Z",
                C(halo,151),C(accent,180),C(gold?"#CC9440":"#4282F7",200),C(glow,154));
            Light(-72,-106,58,17,"#FFFFFF",140);
            Light(31,48,98,59,accent,105);
            dc.Pop();dc.Pop();
        }
        dc.Pop();
    }
}

public sealed class GlassSpectrum : FrameworkElement
{
    private double[]? _bands;
    private Brush _ink=Brushes.Turquoise;
    internal void Draw(double[]? bands,Brush ink)
    {
        _bands=bands;
        _ink=ink;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if(_bands is not {Length:>0} levels || ActualHeight<1 || ActualWidth<1) return;
        double unit=ActualWidth/(levels.Length*2);
        for(int i=0;i<levels.Length*2;i++)
        {
            int index=i<levels.Length?levels.Length-i-1:i-levels.Length;
            double h=3+Math.Clamp(levels[index],0,1)*(ActualHeight-3);
            dc.DrawRoundedRectangle(_ink,null,new Rect(i*unit+1,(ActualHeight-h)/2,Math.Max(1,unit-3),h),3,3);
        }
    }
}
