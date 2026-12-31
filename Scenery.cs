using System.Windows;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public sealed class Scenery : FrameworkElement
{
    internal static readonly CustomTheme Night = new("#67F0D5","#101D30","#081224","#16578E");
    internal static readonly CustomTheme Day = new("#116AB3","#F2F8FF","#E8F4FF","#95DCEC");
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
        var cx=w*.77;var cy=h*.49;
        void Light(double x,double y,double rx,double ry,string color,byte alpha) =>
            dc.DrawEllipse(new RadialGradientBrush(C(color,alpha),C(color,0)),null,new Point(x,y),rx,ry);
        Light(w*.64,h*.19,w*.53,h*.86,glow,158);
        Light(w*.88,h*.28,w*.32,h*.68,accent,107);
        Light(w*.47,h*.97,w*.63,h*.39,glow,95);
        dc.PushTransform(new ScaleTransform(w/1100,h/520));
        var glassEdge=new Pen(new SolidColorBrush(C(ice,42)),1);
        var sheet=Geometry.Parse("M-100,540 C336,392 483,542 722,374 S1119,24 1238,51 L1260,640 H-100 Z");
        for(int i=0;i<4;i++)
        {
            dc.PushTransform(new TranslateTransform(0,28*i));
            dc.DrawGeometry(new LinearGradientBrush(C(accent,(byte)(10+9*i)),C(glow,28),40),glassEdge,sheet);
            dc.Pop();
        }
        dc.Pop();
        // A folded, translucent play ribbon with a cut-out centre and reflected edges.
        if(w>640 && h>184)
        {
            double scale=Math.Min(w/1120,h/570);
            dc.PushTransform(new TranslateTransform(cx,cy));
            dc.PushTransform(new ScaleTransform(scale,scale));
            Light(0,145,165,25,accent,61);
            Light(0,95,225,125,glow,131);
            var rim=new Pen(new SolidColorBrush(C(ice,160)),1.6);
            void Ribbon(string path,params Color[] colors)
            {
                var brush=new LinearGradientBrush { StartPoint=new(.07,.04),EndPoint=new(.87,.91) };
                for(int i=0;i<colors.Length;i++) brush.GradientStops.Add(new(colors[i],(double)i/(colors.Length-1)));
                dc.DrawGeometry(brush,rim,Geometry.Parse(path));
            }
            Ribbon("M-85,-122 Q-109,-108 -109,-71 L-109,74 Q-109,136 -57,114 L82,38 Q142,2 99,-31 L54,-52 L-48,11 L-48,-65 Q-47,-118 -85,-122 Z",
                C(ice,123),C(accent,190),C("#488CFE",200),C(glow,192));
            Ribbon("M-109,42 L-109,-83 Q-109,-149 -54,-120 L111,-30 Q143,-11 109,17 Q98,-4 57,-15 L-47,-71 L-47,8 Z",
                C(ice,232),C(accent,217),C("#14C9BF",168),C(ice,124));
            Ribbon("M-109,41 L51,-44 Q94,-62 119,-23 Q145,8 92,31 L-58,114 Q-110,137 -109,74 Q-92,105 -59,82 L43,28 Q83,7 56,-13 L-109,74 Z",
                C(ice,151),C(accent,180),C("#4282F7",200),C(glow,154));
            Light(-72,-106,80,26,"#FFFFFF",140);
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
