using System.Windows;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public sealed partial class CinemaFace
{
    // The painted backdrops fill the stage. Keep the emblem at its natural aspect
    // ratio even when a playlist, library pane or a narrow window crops the stage.
    private void DrawLegacy(DrawingContext dc)
    {
        void Layer(string key, bool foreground)
        {
            if (!Artwork.TryGetValue(key, out var drawing))
            {
                drawing = new DrawingGroup();
                using (var g = drawing.Open())
                {
                    g.PushClip(new RectangleGeometry(new Rect(0,0,1300,746)));
                    if (foreground) Emblem(g,_id);
                    else Backdrop(g,_id);
                    g.Pop();
                }
                drawing.Freeze();
                Artwork.Add(key,drawing);
            }
            double x = ActualWidth/1300, y = ActualHeight/746;
            if (foreground) x = y = Math.Min(x,y);
            dc.PushTransform(new TranslateTransform((ActualWidth-1300*x)*.5,(ActualHeight-746*y)*.5));
            dc.PushTransform(new ScaleTransform(x,y));
            dc.DrawDrawing(drawing);
            dc.Pop();
            dc.Pop();
        }
        Layer(_id,false);
        Layer(_id + ".emblem",true);
    }

    static void PathFill(DrawingContext g, string geometry, Brush fill, string? border=null, double width=1)
        => g.DrawGeometry(fill,border==null?null:new Pen(B(border),width),Geometry.Parse(geometry));

    static void Center(DrawingContext g, string value, string family, double size, double y,
        Brush ink, bool bold=true)
    {
        var text=Lettering(value,family,size,ink,bold);
        g.DrawText(text,new Point(650-text.Width*.5,y));
    }

    static void Backdrop(DrawingContext g,string id)
    {
        var brush = id switch
        {
            "wmp10" => G("04122A","112B6F","070C29"),
            "wmp11" => G("061225","0D4666","063347","071222"),
            "wmp12" => G("121C2B","17365C","0B1833"),
            "kmp" => G("111017","1C1923","0B0B10"),
            "gom" => G("141414","10100F","060606"),
            _ => G("0D254B","1964AF","074D9D","062357")
        };
        g.DrawRectangle(brush,null,new Rect(0,0,1300,746));
        if (id=="wmp10")
        {
            Light(g,722,376,706,446,"C30086E1");
            Light(g,604,332,370,250,"AC635AF4");
            for(int i=0;i<52;i++)
            {
                g.PushTransform(new RotateTransform((i-26)*1.12,650,373));
                g.DrawGeometry(null,new Pen(B(i%8==0?"6C74EDFF":"3769BCFF"),2),
                    Geometry.Parse("M-120,365 Q375,64 646,364 T1420,377"));
                g.Pop();
            }
            Light(g,1003,520,300,175,"5C27C6FB");
        }
        else if (id=="wmp11")
        {
            Light(g,911,221,816,462,"951BB3CE");
            Light(g,394,362,452,448,"6E21D48D");
            PathFill(g,"M-10,494 Q340,736 713,278 C893,55 1136,28 1320,125 V-10 H-10 Z",
                G("0016B396","308BFCB6","132A83C7"),"528BFCED");
            PathFill(g,"M-10,-10 H698 Q356,216 249,769 H-10 Z",G("122BC2DD","26226AAC","003B7799"));
            PathFill(g,"M-10,418 C368,465 636,827 1310,140 V746 H-10 Z",G("5A5082D9","001B3E9C"));
            for (int i=0;i<18;i++)
            {
                g.PushTransform(new TranslateTransform(0,i*5));
                g.DrawGeometry(null,new Pen(B(i==0?"74C5FFE7":"0FB4EDE2"),i==0?2:1),
                    Geometry.Parse("M-24,663 C427,764 763,59 1320,159"));
                g.Pop();
            }
            Light(g,923,207,139,95,"64C9FFFF");
        }
        else if(id=="wmp12")
        {
            Light(g,652,386,682,448,"632980CA");
            Light(g,628,523,362,128,"7D1797DF");
            for (int i=0;i<5;i++)
            {
                g.PushTransform(new TranslateTransform(0,i*14));
                PathFill(g,"M-12,248 C348,663 784,664 1320,348 L1320,800 H-12 Z",
                    G("0100C5FF","195597D9","02000000"),"2064B2E4");
                g.Pop();
            }
        }
        else if(id=="kmp")
        {
            Light(g,650,346,458,314,"391A102D");
            Light(g,660,534,355,162,"344C2978");
            var lines=new Pen(B("0D9B8BB4"),1);
            for(int x=-750;x<1300;x+=8)
                g.DrawLine(lines,new Point(x,746),new Point(x+746,0));
        }
        else if(id=="gom")
        {
            Light(g,650,314,600,346,"242F2C25");
            Light(g,650,547,256,72,"28FF8200");
        }
        else
        {
            Light(g,684,271,660,472,"704DB8FF");
            PathFill(g,"M-15,92 C453,577 950,652 1320,348 V782 H-15 Z",
                G("00CCFFFF","59499CE9","0C307CF1"),"4973BEFA",3);
            PathFill(g,"M-15,503 C499,766 1089,370 1320,65 V779 H-15 Z",
                G("2991CDF8","0C244883","693489D4"),"5AA1D4F9",2);
            Light(g,1176,217,176,57,"53ADF3FA");
        }
    }

    static void Emblem(DrawingContext g,string id)
    {
        switch(id)
        {
            case "wmp10":
            case "wmp11":
                Light(g,650,338,239,229,"70BAF8FF");
                g.DrawEllipse(G("DDF6FF","72D8F4","12477C"),new Pen(B("153857"),3),new(650,345),141,141);
                g.DrawEllipse(G("163666","438CB5","DEFFFF"),null,new(650,345),134,134);
                g.DrawEllipse(G("57C7FE","0872CA","032E6D","2EC8EB"),new Pen(B("77D9FD"),3),new(650,345),124,124);
                PathFill(g,"M616,271 Q606,267 606,280 V410 Q606,423 618,417 L729,353 Q741,345 729,337 Z",
                    G("FFDA4D","FF9C13","F45B02"),"FFF4BF",6);
                g.DrawEllipse(G("D6FFFFFF","0AFFFFFF"),null,new(650,290),102,61);
                Light(g,624,236,67,18,"DEFFFFFF");
                Center(g,"Windows Media Player","Segoe UI",38,511,B("E3F8FF"),false);
                break;
            case "wmp12":
                Light(g,650,488,252,54,"8CA4E5FF");
                void Tile(double angle,double x,double y,string top,string bottom)
                {
                    g.PushTransform(new RotateTransform(angle,650,358));
                    g.DrawRoundedRectangle(G(top,bottom),new Pen(B("D4EFFEFF"),5),new(x,y,240,213),24,24);
                    g.DrawRoundedRectangle(G("92FFFFFF","00FFFFFF"),null,new(x+5,y+5,230,90),18,18);
                    g.Pop();
                }
                Tile(-17,511,224,"1699E2","024399");
                Tile(12,536,226,"63DFF9","036CB0");
                Tile(0,530,256,"FFCB5D","E9530C");
                PathFill(g,"M626,303 Q611,298 611,315 V416 Q611,427 626,421 L712,374 Q733,363 713,352 Z",
                    G("FFFFFF","FFEECB"),"C85C18",3);
                Center(g,"Windows Media Player","Segoe UI",38,513,B("DFEDFF"),false);
                break;
            case "kmp":
                Light(g,643,314,226,213,"51452774");
                PathFill(g,"M474,210 H594 L709,327 L594,444 H474 L591,327 Z",
                    G("B692FF","8C59EE","5837A7"),"BD9AE4",2);
                PathFill(g,"M603,210 H719 L837,327 L719,444 H603 L721,327 Z",
                    G("F2D9FF","AA8BEE","8555D6"),"CDA7F5",2);
                PathFill(g,"M475,211 H594 L709,327 H593 Z M605,211 H720 L836,327 H721 Z",
                    G("2AFFFFFF","08FFFFFF"));
                Center(g,"KMPlayer","Segoe UI",67,466,G("F3ECFC","C8BCD9"));
                break;
            case "gom":
                void Pad(double x,double y,double rx,double ry,double tilt)
                {
                    g.PushTransform(new RotateTransform(tilt,x,y));
                    g.DrawEllipse(G("FFD789","FF9209","E95002"),new Pen(B("8A3D07"),4),new(x,y),rx,ry);
                    g.DrawEllipse(G("CBFFFFFF","00FFFFFF"),null,new(x,y-ry*.5),rx*.8,ry*.42);
                    g.Pop();
                }
                Pad(510,296,32,43,-24);
                Pad(591,231,39,49,-12);
                Pad(694,223,43,53,12);
                Pad(785,276,34,45,28);
                PathFill(g,"M539,401 C571,262 705,243 762,381 C786,433 750,480 711,470 Q652,447 594,470 C552,479 521,452 539,401 Z",
                    G("FFBC33","F88708","E04D01"),"793105",4);
                PathFill(g,"M570,376 Q648,248 728,359 Q662,335 570,376 Z",G("BBFFFFFF","04FFEDBD"));
                Center(g,"GOM Player","Arial",58,504,G("FFFFFF","C1B9AD"));
                break;
            default:
                Light(g,650,332,273,244,"9A96E2FF");
                g.DrawEllipse(G("F9FDFF","C3DDFA","244B88"),new Pen(B("ADCFFF"),3),new(650,320),149,149);
                g.DrawEllipse(G("53C2EA","0B71C6","0A4489","428CE0"),new Pen(B("114D8C"),3),new(650,320),137,137);
                PathFill(g,"M599,403 V259 H644 V285 Q682,241 734,266 L716,308 Q649,282 649,361 V403 Z",
                    G("FFFFFF","D3EAF6"),"114379",3);
                g.DrawEllipse(G("91FFFFFF","02FFFFFF"),null,new(650,249),109,53);
                Center(g,"RealPlayer","Arial",62,493,G("FFFFFF","C2E4FE"));
                break;
        }
    }
}
