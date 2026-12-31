using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;

namespace CloudCoreMediaPlayer;

internal sealed partial class MovieControls
{
    void Bars(double top, double bottom, Brush title, Brush controls)
    {
        Top.Width = Bottom.Width = 960;
        Top.Height = top;
        Bottom.Height = bottom;
        Top.Background = title;
        Bottom.Background = controls;
    }

    static void Shape(Canvas canvas, string data, double x, double y, double width, double height,
        Brush fill, string? border = null)
        => Place(canvas, new ShapePath
        {
            Data = Geometry.Parse(data), Fill = fill, Stretch = Stretch.Fill, IsHitTestVisible = false,
            Stroke = border == null ? null : Ink(border)
        }, x, y, width, height);

    void WindowButtons(string ink, bool glass, string? red = null)
    {
        string[] commands = ["minimize", "maximize", "close"];
        string[] tips = ["Minimize", "Maximize", "Close"];
        string[] icons = ["\uE921", "\uE922", "\uE8BB"];
        for (int i = 0; i < 3; i++)
        {
            var panel = !glass ? null : i == 2 ? Shade("FFCEB7","F58060","BF3218","EC7036")
                : Shade("9DFFFFFF","50EEEEEE","305683AD","6087C5F4");
            Key(Top,commands[i],tips[i],icons[i],842+34*i,glass?0:3,i==2?43:34,glass?24:28,12,
                i==2 ? red ?? ink : ink,panel,glass?"80567589":null,glass?3:0);
        }
    }

    void Title(double x, double y, double w, double h, string ink, string fallback = "", double size = 14)
    {
        var t = Label(Top,"",x,y,w,h,size,ink,false,TextAlignment.Left,"Segoe UI");
        _refresh.Add(s=>t.Text = s.Status.Length > 0 ? s.Status : s.Active ? s.Title : fallback);
    }

    void Clock(double x, double y, double w, double h, string ink, bool total = true)
    {
        var t = Label(Bottom,"",x,y,w,h,15,ink,false,font:"Consolas");
        _refresh.Add(s=>t.Text = total ? s.Elapsed + " / " + s.Duration : s.Elapsed);
    }

    void GlassPlay(double x, double y, double d, string high, string low, string edge)
    {
        Panel(Bottom,x,y,d,d,Shade("314558","FEFFFF"),"596476",d/2);
        Panel(Bottom,x+2,y+2,d-4,d-4,Shade("FFFFFF",high,low,high),edge,d/2);
        Panel(Bottom,x+5,y+3,d-10,d*.44,Shade("B0FFFFFF","19FFFFFF"),null,d*.22);
        Key(Bottom,"toggle","Play or pause","\uE768",x,y,d,d,d*.43,"FFFFFF",round:d/2);
    }

    void ModeButtons(double x, double y, string ink, string highlight)
    {
        var shuffle = Key(Bottom,"shuffle","Shuffle","\uE8B1",x,y,34,34,17,ink);
        var repeat = Key(Bottom,"repeat","Repeat","\uE8EE",x+35,y,34,34,17,ink);
        var off = Ink(ink);
        var on = Ink(highlight);
        _refresh.Add(s=>
        {
            shuffle.Foreground = s.Shuffle ? on : off;
            repeat.Foreground = s.Repeat != 0 ? on : off;
            repeat.Text = s.Repeat == 2 ? "\uE8ED" : "\uE8EE";
        });
    }

    void Vista()
    {
        Bars(76,86,Shade("69819F","2A3D50","243347","161F2A"),Shade("333E49","171C24","0B1016","1F2A39"));
        Panel(Top,0,0,960,1,Ink("BCD4EB"));
        Key(Top,"options","CC Player menu","\uE768",12,8,23,23,12,"FFFFFF",Shade("FFE39D","F2740D"),"FFE7B9",12);
        Label(Top,"Windows Media Player",42,1,192,35,15,"FAFCFF",false,TextAlignment.Left,"Segoe UI");
        Title(235,1,592,35,"C3D9F0");
        WindowButtons("FFFFFF",true);
        Panel(Top,0,37,960,39,Shade("56616D","303D48","151F2C","1F2937"),"0C1522");
        Key(Top,"prev","Previous","\uE72B",10,40,29,29,15,"FFFFFF",Shade("93CEFF","1368BB","0D366C"),"BCDFF4",15);
        Key(Top,"next","Next","\uE72A",42,40,29,29,15,"FFFFFF",Shade("8FA1AD","283341","15232C"),"C4D1DF",15);
        string[] labels = ["Now Playing","Library","Play","Tools","Settings"];
        string[] commands = ["controls","list","files","tools","settings"];
        for (int i=0;i<labels.Length;i++)
        {
            int x = 86+i*122;
            if (i == 0)
                Shape(Top,"M0,36 L5,5 Q6,0 13,0 H112 Q118,0 119,6 L124,36 Z",x,39,124,36,
                    Shade("61D1FF","1680C6","034372","1A98CF"),"A3DDF5");
            Panel(Top,x+122,42,1,27,Ink("4C8490A1"));
            Key(Top,commands[i],labels[i],labels[i]+"   ▾",x+2,39,120,35,14,"FFFFFF",font:"Segoe UI",bold:i==0);
        }
        Key(Top,"open","Open files","\uE8E5",806,39,34,34,17,"D3F2FF");
        Key(Top,"captions","Subtitles","\uE7F0",842,39,34,34,17,"D3F2FF");
        Key(Top,"list","Playlist","\uE90B",878,39,34,34,16,"D3F2FF");
        Key(Top,"about","About CC Player","\uE897",914,39,34,34,17,"D3F2FF");
        Panel(Bottom,0,0,960,1,Ink("60758C"));
        Slider(false,6,0,948,22,6,14,Blue,"060C13",Shade("E3FFFC","49C7FF","257BCD"));
        Shape(Bottom,"M0,0 H450 L426,49 Q423,53 416,53 H34 Q27,53 24,49 Z",255,22,450,53,
            Shade("586470","353F4D","142331","1F2833"),"6A7A8A");
        ModeButtons(200,33,"CBD9E5","55DFFF");
        Key(Bottom,"stop","Stop","\uE71A",284,33,37,34,14,"CED9E5");
        Panel(Bottom,333,30,294,40,Shade("6A8091","495563","141B22","273C4B"),"889FB8",21);
        Key(Bottom,"prev","Previous","\uE892",333,30,116,40,18,"FFFFFF");
        Key(Bottom,"next","Next","\uE893",511,30,116,40,18,"FFFFFF");
        GlassPlay(449,19,62,"44CBFF","003E9D","073B6A");
        Key(Bottom,"mute","Mute","\uE767",644,33,34,34,18,"F3FAFC");
        Slider(true,683,33,100,34,6,15,Blue,"111820",Ink("5BCCFA"));
        Clock(8,30,180,39,"B8EBFB");
        Key(Bottom,"eq","Equalizer","\uE9E9",839,32,34,34,16,"EBF9FF");
        Key(Bottom,"options","More options","\uE713",876,32,34,34,17,"EBF9FF");
        Key(Bottom,"fullscreen","Full screen","\uE740",912,32,38,34,19,"EBF9FF");
    }

    void Aero()
    {
        Bars(36,80,Shade("E9F4FD","C4DDF2","ACC7DB"),Shade("F8FCFD","DFEBF6","C3D9EE","DCECF8"));
        Panel(Top,1,1,958,34,Brushes.Transparent,"C3FAFFFF",4);
        Key(Top,"options","CC Player menu","\uE768",10,6,24,24,12,"FFFFFF",Shade("FFCD56","F4781D","EE4B0F"),"FFFFFF",13);
        Title(43,0,592,36,"12293E","Windows Media Player",15);
        Key(Top,"open","Open files","\uE8E5",683,3,32,30,17,"2D527B");
        Key(Top,"list","Playlist","\uE90B",718,3,32,30,17,"2D527B");
        Key(Top,"settings","Settings","\uE713",753,3,32,30,17,"2D527B");
        Key(Top,"about","About CC Player","\uE897",788,3,32,30,17,"2D527B");
        WindowButtons("173449",true,"FFFFFF");
        Panel(Bottom,0,0,960,1,Ink("8999B2"));
        Slider(false,8,0,944,21,5,13,Shade("F9FFFF","7ADCF6","158DDF"),"98ACBC",Shade("98F2FA","329CEE"));
        Clock(13,27,180,38,"39546A");
        ModeButtons(214,29,"425C73","0084CA");
        Key(Bottom,"stop","Stop","\uE71A",287,28,35,35,14,"365572");
        Panel(Bottom,328,24,304,44,Shade("7694AC","FCFFFF"),"D6EFF6",22);
        Panel(Bottom,330,26,300,40,Shade("FFFFFF","EDF5FC","BDCFE6","EDF7FC"),"92A4B4",20);
        Key(Bottom,"prev","Previous","\uE892",330,26,120,40,22,"315472");
        Key(Bottom,"next","Next","\uE893",510,26,120,40,22,"315472");
        GlassPlay(450,16,60,"39BFFF","0051AF","225480");
        Key(Bottom,"mute","Mute","\uE767",641,28,36,36,19,"304B60");
        Slider(true,677,28,112,36,6,14,Chrome,"91A7B8",Ink("23AEFB"));
        Key(Bottom,"audio","Audio tracks","\uE8D6",836,28,34,36,18,"315674");
        Key(Bottom,"captions","Subtitles","\uE7F0",874,28,34,36,18,"315674");
        Key(Bottom,"fullscreen","Full screen","\uE740",912,28,36,36,18,"315674");
    }

    void Carbon()
    {
        Bars(36,74,Shade("36333D","25252B","1A1A20"),Shade("29292F","24242B","151519"));
        Shape(Top,"M0,0 H147 L118,36 H0 Z",0,0,154,36,Shade("8859C6","5A378D","442174"));
        Label(Top,"KMPlayer",14,0,94,36,17,"FFFFFF",true,TextAlignment.Left,"Segoe UI");
        Label(Top,"▾",100,0,22,36,15,"FFFFFF");
        Hit(Top,"options","CC Player menu",2,2,125,32);
        Title(163,0,475,36,"DAD9E0");
        Key(Top,"about","About CC Player","\uE897",685,3,32,29,14,"EAEAF0");
        Key(Top,"open","Open files","\uE8E5",721,3,32,29,15,"EAEAF0");
        Key(Top,"settings","Settings","\uE713",757,3,32,29,15,"EAEAF0");
        Key(Top,"list","Playlist","\uE90B",793,3,32,29,15,"EAEAF0");
        Panel(Top,832,8,1,19,Ink("47484F"));
        WindowButtons("E3E4EC",false);
        Panel(Top,0,35,960,1,Ink("574078"));
        Panel(Bottom,0,0,960,1,Ink("50515C"));
        var violet = Shade("F1DEFF","B57FF5","7C43DB");
        Slider(false,7,0,946,22,5,13,violet,"100F14",Shade("CD85FF","8735F8"));
        Shape(Bottom,"M0,0 H98 L72,51 H0 Z",0,23,105,51,Shade("AE73E5","9059D7","6333B0"),"B686F9");
        Key(Bottom,"toggle","Play or pause","\uE768",0,23,82,51,25,"FFFFFF");
        Key(Bottom,"stop","Stop","\uE71A",101,29,39,36,16,"DADAE4");
        Key(Bottom,"prev","Previous","\uE892",144,29,39,36,19,"DADAE4");
        Key(Bottom,"next","Next","\uE893",185,29,39,36,19,"DADAE4");
        Panel(Bottom,234,35,1,24,Ink("55525F"));
        Clock(247,28,183,37,"E6E2F4");
        ModeButtons(449,30,"AEACBC","CA88FF");
        Key(Bottom,"mute","Mute","\uE767",535,28,36,37,17,"DADAE4");
        Slider(true,574,28,126,37,5,13,violet,"100F14",Ink("A467EF"));
        Panel(Bottom,720,35,1,24,Ink("55525F"));
        Key(Bottom,"eq","Equalizer","\uE9E9",736,28,38,37,17,"DADAE4");
        Key(Bottom,"audio","Audio tracks","\uE8D6",777,28,38,37,17,"DADAE4");
        Key(Bottom,"captions","Subtitles","\uE7F0",818,28,38,37,18,"DADAE4");
        Key(Bottom,"list","Playlist","\uE90B",859,28,38,37,17,"DADAE4");
        Key(Bottom,"fullscreen","Full screen","\uE740",903,28,44,37,19,"C78DFF");
    }

    void Ember()
    {
        Bars(32,78,Shade("4A4947","30302F","282827"),Shade("484847","343434","282828"));
        var orange = Shade("FFDB87","FF991E","E45B02");
        Panel(Top,0,0,960,1,Ink("716F68"));
        for (int i=0;i<4;i++)
            Panel(Top,9+i*5,6+Math.Abs(i-1.5)*1.8,4.5,6,orange,null,3);
        Panel(Top,12,14,15,12,orange,null,7);
        Label(Top,"GOM Player  ▾",36,0,114,32,14,"FFA838",true,TextAlignment.Left,"Segoe UI");
        Hit(Top,"options","CC Player menu",5,2,141,29);
        Title(155,0,510,32,"F1F1F1");
        Key(Top,"about","About CC Player","\uE897",718,2,32,28,15,"DBDBDB");
        Key(Top,"settings","Settings","\uE713",755,2,32,28,15,"DBDBDB");
        Key(Top,"fullscreen","Full screen","\uE740",792,2,32,28,15,"DBDBDB");
        WindowButtons("E4E3E2",false,"FFB45C");
        Panel(Bottom,0,0,960,1,Ink("797872"));
        Panel(Bottom,0,22,960,1,Ink("252421"));
        Slider(false,8,0,944,22,7,14,orange,"151515",Shade("FFC85D","FF8000","DD5C00"));
        var steel = Shade("777674","414140","272725","484848");
        Panel(Bottom,12,23,206,52,Shade("1F1E1B","5B5958"),"1B1919",26);
        Panel(Bottom,16,27,198,44,steel,"7E7B76",23);
        Panel(Bottom,15,23,52,52,Shade("FADD92","FFA82A","F07100","FFBB4C"),"100E0B",28);
        Key(Bottom,"toggle","Play or pause","\uE768",16,24,50,50,22,"342415",round:25);
        Key(Bottom,"stop","Stop","\uE71A",68,29,42,40,15,"F1F1F1");
        Key(Bottom,"prev","Previous","\uE892",111,29,48,40,18,"F1F1F1");
        Key(Bottom,"next","Next","\uE893",160,29,49,40,18,"F1F1F1");
        Key(Bottom,"open","Open files","⏏",230,33,42,33,17,"EFEFEF",steel,"121212",7,"Segoe UI Symbol");
        Panel(Bottom,287,33,187,32,Shade("101010","252522"),"5A5A55",5);
        Clock(291,32,179,33,"FFC36D");
        ModeButtons(486,32,"DBDAD8","FF982C");
        Key(Bottom,"mute","Mute","\uE767",565,31,37,36,18,"F2F2F1");
        Slider(true,608,31,125,36,7,16,Chrome,"151515",orange);
        string[] labels = ["SUB","EQ","PL"];
        string[] commands = ["captions","eq","list"];
        string[] tips = ["Subtitles","Equalizer","Playlist"];
        for (int i=0;i<3;i++)
            Key(Bottom,commands[i],tips[i],labels[i],755+i*48,33,45,33,13,"F2F2F2",steel,"121212",5,"Arial",true);
        Key(Bottom,"fullscreen","Full screen","\uE740",902,33,45,33,17,"FFB355",steel,"121212",5);
    }

    void Silver()
    {
        Bars(70,74,Shade("F7FCFF","B4C2D3","ECF3F8","B3C0CA"),Shade("C6D0DD","EDF3F8","A9B5C2","D7E3EE"));
        var blue = Shade("8DCBF3","3A83CB","164B8D","4094D4");
        Key(Top,"options","CC Player menu","r",8,5,26,26,20,"FFFFFF",blue,"24466D",13,"Arial",true);
        Label(Top,"RealPlayer",42,0,125,35,17,"173C65",true,TextAlignment.Left,"Arial");
        Title(158,0,629,35,"364A5C");
        WindowButtons("173449",true,"FFFFFF");
        Panel(Top,0,35,960,35,Shade("456484","254875","12365D","183A58"));
        Key(Top,"files","File menu","File   ▾",3,36,81,32,14,"FFFFFF",font:"Segoe UI");
        string[] tabs = ["Now Playing","My Library","Open Videos","Open Music"];
        string[] commands = ["controls","list","video","music"];
        for(int i=3;i>=0;i--)
        {
            int x = 90 + i*142;
            Shape(Top,"M0,34 L9,5 Q12,0 19,0 H126 Q134,0 137,7 L153,34 Z",x,37,158,33,
                i==0?Shade("FFFFFF","E3EEF7","C7D8E7"):blue,"3A5473");
            Key(Top,commands[i],tabs[i],tabs[i],x+8,38,141,31,14,i==0?"173755":"F3F8FF",font:"Segoe UI",bold:i==0);
        }
        Key(Top,"tools","Tools","Tools   ▾",721,36,92,32,14,"F2F9FF",font:"Segoe UI");
        Key(Top,"settings","Settings","\uE713",827,36,37,32,16,"F2F9FF");
        Key(Top,"about","About CC Player","\uE897",869,36,37,32,16,"F2F9FF");
        Key(Top,"fullscreen","Full screen","\uE740",911,36,37,32,17,"F2F9FF");
        Panel(Bottom,0,0,960,1,Ink("8296B1"));
        Shape(Bottom,"M0,0 H281 L244,74 H0 Z",0,0,283,74,Shade("FAFEFF","BCCAD9","A0B2C7"),"738DA3");
        Panel(Bottom,16,14,224,45,Shade("8595AB","FAFFFF"),"788CA3",23);
        Panel(Bottom,19,17,218,39,Chrome,"9EAEBB",20);
        Key(Bottom,"prev","Previous","\uE892",19,17,48,39,16,"265385");
        GlassPlay(68,4,65,"67C8FD","004D94","2C5880");
        Key(Bottom,"stop","Stop","\uE71A",135,17,42,39,14,"265385");
        Key(Bottom,"next","Next","\uE893",180,17,48,39,16,"265385");
        Panel(Bottom,285,6,650,26,Shade("1A3658","294F74"),"F0FCFF",5);
        Slider(false,292,7,634,24,5,15,Chrome,"142839",Shade("92D9FF","42AEF4"));
        Clock(287,33,183,35,"263E5C");
        Key(Bottom,"open","Open files","\uE8E5",485,34,33,34,17,"245389");
        Key(Bottom,"mute","Mute","\uE767",528,34,33,34,17,"245389");
        Slider(true,564,34,104,34,6,15,Chrome,"6E8096",blue);
        Key(Bottom,"captions","Subtitles","\uE7F0",694,34,35,34,18,"245389");
        Key(Bottom,"eq","Equalizer","\uE9E9",730,34,35,34,17,"245389");
        Key(Bottom,"list","Playlist","Playlist   ▴",788,37,99,28,14,"174164",Chrome,"7389A4",5,"Segoe UI");
        Key(Bottom,"fullscreen","Full screen","\uE740",895,34,38,34,17,"245389");
    }
}
