using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace CloudCoreMediaPlayer;

internal sealed partial class MovieControls
{
    readonly Action<string,double> _send;
    readonly string _id;
    internal readonly Canvas Top = new(), Bottom = new();
    internal readonly Viewbox Header, Transport;
    readonly List<Action<DeckState>> _refresh = [];
    internal double Width => Top.Width;
    static Brush Ink(string color) => PlayerSkin.Paint("#"+color);
    static LinearGradientBrush Shade(params string[] colors)
    {
        var b=new LinearGradientBrush { StartPoint = new(0,0), EndPoint = new(0,1) };
        for(int i=0;i<colors.Length;i++) b.GradientStops.Add(new((Color)ColorConverter.ConvertFromString("#"+colors[i]),(double)i/(colors.Length-1)));
        return b;
    }
    static readonly Brush Chrome = Shade("FFFFFF","F8F8F8","D6D6D6","EEEEEE","FDFDFD");
    static readonly Brush Blue = Shade("F7FEFF","C4E3FF","93BBE8","C7F9FF");
    static readonly Brush Smoke = Shade("999999","65666B","39414D","898B90");
    internal MovieControls(string id, Action<string,double> send)
    {
        _id=id; _send=send;
        switch(id)
        {
            case "classic": Classic(); break;
            case "dvd": Dvd(); break;
            case "wmp10": Royale(); break;
            case "wmp11": Vista(); break;
            case "wmp12": Aero(); break;
            case "kmp": Carbon(); break;
            case "gom": Ember(); break;
            case "real": Silver(); break;
            default: Divx(); break;
        }
        Header = new Viewbox { Child=Top,Stretch=Stretch.Fill, ClipToBounds=true };
        Transport = new Viewbox { Child=Bottom,Stretch=Stretch.Fill,ClipToBounds=true };
        Update(new());
    }

    internal void Update(DeckState state)
    {
        foreach(var action in _refresh) action(state);
    }
    internal void Resize(double width)
    {
        double scale = Math.Clamp(width/Width, _id switch { "dvd"=>.69, "divx"=>.92, _=>.72 },
            _id switch { "dvd"=>1.3, "classic"=>1.2, "divx"=>1.85, _=>1.4 });
        Header.Height=Top.Height*scale;
        Transport.Height=Bottom.Height*scale;
    }
    static T Place<T>(Canvas c,T element,double x,double y,double w,double h) where T:FrameworkElement
    {
        element.Width=w;element.Height=h;
        Canvas.SetLeft(element,x);Canvas.SetTop(element,y);c.Children.Add(element);
        return element;
    }
    static Border Panel(Canvas c,double x,double y,double w,double h,Brush fill,string? rim=null,double r=0)
        => Place(c,new Border {Background=fill, BorderBrush=rim==null?null:Ink(rim),
            BorderThickness=new Thickness(rim==null?0:1),CornerRadius=new CornerRadius(r)},x,y,w,h);

    static TextBlock Label(Canvas c,string text,double x,double y,double w,double h,double size,string color,bool bold=false,
        TextAlignment align=TextAlignment.Center,string font="Tahoma")
    {
        var t=new TextBlock {Text=text,FontFamily=new(font),FontSize=size,Foreground=Ink(color),TextAlignment=align,
            FontWeight=bold?FontWeights.Bold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis,IsHitTestVisible=false };
        Panel(c,x,y,w,h,Brushes.Transparent).Child=t;
        return t;
    }
    Border Hit(Canvas c,string key,string tip,double x,double y,double w,double h,double radius=0)
    {
        var b=Panel(c,x,y,w,h,Brushes.Transparent,null,radius);
        b.ToolTip=tip; b.Cursor=Cursors.Hand;
        AutomationProperties.SetName(b,tip);
        WindowChrome.SetIsHitTestVisibleInChrome(b,true);
        b.MouseEnter+=(_,_)=>b.Background=Ink("4D84CEFF");
        b.MouseLeave+=(_,_)=>b.Background=Brushes.Transparent;
        b.MouseLeftButtonDown+=(_,e)=>{ e.Handled=true;b.CaptureMouse();b.Background=Ink("70A5C7F8"); };
        b.MouseLeftButtonUp+=(_,e)=>
        {
            e.Handled=true;
            if(!b.IsMouseCaptured)return;
            b.ReleaseMouseCapture();
            b.Background=Brushes.Transparent;
            if(b.IsMouseOver)_send(key,0);
        };
        return b;
    }
    TextBlock Key(Canvas c,string command,string tip,string glyph,double x,double y,double w,double h,double size,
        string color, Brush? bg=null,string? rim=null,double round=0,string font="Segoe MDL2 Assets",bool bold=false)
    {
        if(bg!=null) Panel(c,x,y,w,h,bg,rim,round);
        var t=Label(c,glyph,x,y,w,h,size,color,bold,TextAlignment.Center,font);
        Hit(c,command,tip,x,y,w,h,round);
        if(command=="toggle")_refresh.Add(s=>t.Text=s.Playing?"\uE769":"\uE768");
        if(command=="mute")_refresh.Add(s=>t.Text=s.Muted||s.Volume==0?"\uE74F":"\uE767");
        return t;
    }
    void Slider(bool volume,double x,double y,double w,double h,double track,double knob,Brush fill,string baseColor,Brush accent)
    {
        double cy=y+h/2, start=x+knob/2, span=w-knob;
        Panel(Bottom,start,cy-track/2,span,track,Ink(baseColor),null,track/2);
        var progress=Panel(Bottom,start,cy-track/2,0,track,accent,null,track/2);
        var thumb=Panel(Bottom,x,cy-knob/2,knob,knob,fill,_id=="classic"?"4A86BA":"676B6F",knob/2);
        var target=Panel(Bottom,x,y,w,h,Brushes.Transparent);
        target.ToolTip=volume?"Volume":"Seek"; target.Cursor=Cursors.Hand;
        AutomationProperties.SetName(target,(string)target.ToolTip);
        void Show(double v)
        {
            var n=Math.Clamp(v,0,1);
            progress.Width=n*span; Canvas.SetLeft(thumb,x+n*span);
        }
        void Set(MouseEventArgs e, bool end)
        {
            double val=Math.Clamp((e.GetPosition(target).X-knob/2)/span,0,1);
            Show(val);
            if(volume||end)_send(volume?"volume":"seek",val);
        }
        target.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;target.CaptureMouse();Set(e,false);};
        target.MouseMove+=(_,e)=>{if(target.IsMouseCaptured)Set(e,false);};
        target.MouseLeftButtonUp+=(_,e)=>{if(target.IsMouseCaptured){Set(e,true);target.ReleaseMouseCapture();}e.Handled=true;};
        _refresh.Add(s=>{ if(!target.IsMouseCaptured) Show(volume?(s.Muted?0:s.Volume):s.Progress); });
    }

    void Classic()
    {
        Top.Width=Bottom.Width=480;Top.Height=100;Bottom.Height=94;
        Top.Background=Shade("206CFF","043ADF","0034B5","144BCD");
        Panel(Top,4,3,472,45,Shade("3685FF","095ADD","0645B9","154EA9"),"4497FF",6);
        Key(Top,"options","CC Player menu","\uE768",10,14,20,21,11,"E4F1FF",Shade("4276C1","142E7D"),"7097E0",11);
        Label(Top,"Windows Media Player",35,3,310,44,18,"FFFFFF",true,TextAlignment.Left);
        for(int i=0;i<3;i++)
        {
            var brush=i==2?Shade("FD9982","DA4B2A","B42119"):Shade("8CC9FF","438DFF","0450C9");
            Key(Top,new[]{"minimize","maximize","close"}[i],new[]{"Minimize","Maximize","Close"}[i],
                new[]{"\uE921","\uE922","\uE8BB"}[i],361+i*38,10,34,33,16,"FFFFFF",brush,"D9F1FF",5);
        }
        Panel(Top,4,48,472,33,Shade("FAFAFA","F0EFEC","D8DDE5"));
        string[] tabs=["File","View","Play","Tools","Help"];
        for(int i=0;i<5;i++)
            Key(Top,new[]{"files","view","controls","tools","about"}[i],tabs[i],tabs[i],5+i*73,48,72,33,16,"152035",font:"Tahoma");
        Panel(Top,4,81,472,19,Shade("D4E5F6","758BAC","526C93","B7C1E0"));
        Panel(Top,324,81,152,19,Shade("5B94DB","053789","285DAB"),"38639B",3);
        Key(Top,"list","Playlist","\uE90B",346,81,37,19,13,"FFFFFF");
        Key(Top,"settings","Settings","\uE713",431,81,35,19,14,"FFFFFF");
        Bottom.Background=Shade("0A2353","729BCD","3D8DDE","1766DE","265CDC");
        Panel(Bottom,0,0,480,24,Shade("284671","040F25"));
        Key(Bottom,"toggle","Play or pause","\uE768",21,1,49,22,13,"253968",Blue);
        var title=Label(Bottom,"",79,0,259,24,14,"BCD4F7",false,TextAlignment.Left);
        var time=Label(Bottom,"",340,0,135,24,14,"E5EBFF",false,TextAlignment.Right);
        _refresh.Add(s=>{title.Text=s.Status.Length>0?s.Status:s.Title;time.Text=s.Elapsed+" / "+s.Duration;});
        Slider(false,5,21,468,26,5,13,Blue,"18447C",Ink("BAE489"));
        Key(Bottom,"toggle","Play or pause","\uE768",7,38,43,43,18,"254C8E",Blue,"18418F",24);
        Key(Bottom,"stop","Stop","\uE71A",55,49,25,29,11,"143674",Blue,"153876",14);
        Key(Bottom,"prev","Previous","\uE892",88,60,33,19,12,"10386E",Blue,"123678",11);
        Key(Bottom,"next","Next","\uE893",121,60,33,19,12,"10386E",Blue,"123678",11);
        Key(Bottom,"mute","Mute","\uE767",168,57,34,22,13,"133877",Blue,"174986",11);
        Slider(true,206,51,90,30,6,13,Blue,"132E72",Ink("BBF480"));
        Key(Bottom,"open","Open files","\uE8E5",329,49,31,32,16,"D9F2FF");
        Key(Bottom,"eq","Equalizer","\uE9E9",365,49,31,32,16,"D9F2FF");
        Key(Bottom,"captions","Subtitles","\uE7F0",401,49,31,32,17,"D9F2FF");
        Key(Bottom,"fullscreen","Full screen","\uE740",437,49,31,32,17,"D9F2FF");
    }

    void Dvd()
    {
        Top.Width=Bottom.Width=1300;Top.Height=62;Bottom.Height=61;
        Top.Background=Shade("434343","373737","242426","282628");
        Label(Top,"PowerDVD",9,0,151,60,27,"F7F9FB",true,TextAlignment.Center,"Arial");
        Key(Top,"open","Open media","\uE74A",164,24,22,22,13,"FFFFFF",Shade("1284F4","045AB1"),"98DCF8",12);
        string[] tabs=["Movie","Video","Photo","Music","Device"];
        string[] hues=["65BCFB","838F55","A38D43","916D44","6B5E86"];
        for(int i=4;i>=0;i--)
        {
            int x=198+120*i;
            var shape=Geometry.Parse("M0,26 L6,4 Q7,0 12,0 H118 Q123,0 124,5 L132,26 Z");
            Place(Top,new System.Windows.Shapes.Path {Data=shape,Stretch=Stretch.Fill,
                Fill=Shade(i==0?"9BDEFF":hues[i],hues[i]),Stroke=Ink("242932")},x,i==0?34:38,134,i==0?28:24);
            Key(Top,new[]{"files","video","photo","music","folder"}[i],new[]{"Open media","Video files","Open photo","Audio files","Browse a folder or device"}[i],
                tabs[i]+(i==0?"   \u25BE":""),x+6,35,117,27,14,i==0?"073257":"F5F7FA",font:"Segoe UI",bold:i==0);
        }
        Panel(Top,0,60,1300,2,Ink("69B7E7"));
        var label=Label(Top,"",821,28,451,29,15,"BDD7F5",false,TextAlignment.Right);
        _refresh.Add(s=>label.Text=s.Status!=""?s.Status:s.Active?s.Title:"");
        for(int i=0;i<6;i++)
            Key(Top,new[]{"settings","list","about","minimize","maximize","close"}[i],
                new[]{"Settings","Playlist","About","Minimize","Maximize","Close"}[i],
                new[]{"\uE713","\uE7F4","\uE897","\uE921","\uE922","\uE8BB"}[i],
                1115+i*30,0,29,32,i<3?16:12,"F3F3F3");
        Bottom.Background=Shade("434446","303030","2A2A2A");
        var a=Label(Bottom,"",2,0,75,16,12,"F1F1F1",false,font:"Consolas");
        var b=Label(Bottom,"",1225,0,75,16,12,"F1F1F1",false,font:"Consolas");
        _refresh.Add(s=>{a.Text=s.Elapsed;b.Text=s.Duration;});
        Slider(false,77,0,1145,16,3,8,Chrome,"808184",Ink("65BBFA"));
        Key(Bottom,"open","Open files","\uE8E5",448,18,33,34,19,"E3E4E9");
        Key(Bottom,"folder","Add folder","\uE838",481,18,33,34,17,"E3E4E9");
        Key(Bottom,"list","Playlist","\uE90B",514,18,33,34,17,"E3E4E9");
        Key(Bottom,"prev","Previous","\uE892",548,18,37,34,17,"C4C6CD");
        Key(Bottom,"stop","Stop","\uE71A",586,18,37,34,16,"C4C6CD");
        Key(Bottom,"toggle","Play or pause","\uE768",628,12,43,43,23,"FFFFFF",Smoke,"FFFFFF",22);
        Key(Bottom,"next","Next","\uE893",678,18,35,34,17,"C4C6CD");
        Key(Bottom,"mute","Mute","\uE767",720,18,36,34,18,"FAFAFA");
        Slider(true,760,18,63,34,3,13,Chrome,"535862",Ink("72B6E5"));
        Key(Bottom,"audio","Audio tracks and equalizer","\uE8D6",829,18,37,34,20,"8AE5FF");
        Key(Bottom,"captions","Subtitles","\uE7F0",871,18,37,34,21,"8AE5FF");
        Key(Bottom,"options","More options","\uE713",901,18,31,34,16,"E3E4E9");
        Key(Bottom,"fullscreen","Full screen","\uE740",1258,17,33,35,17,"F3F3F3");
    }
    void Divx()
    {
        Top.Width=Bottom.Width=460;Top.Height=23;Bottom.Height=55;
        Top.Background=Brushes.White;
        Bottom.Background=Shade("FFFFFF","F7F7F7","D3D3D3");
        Place(Top,new System.Windows.Shapes.Path{Data=CinemaFace.Mark,Stretch=Stretch.Fill,Fill=Ink("363636")},206,7,49,11);
        Hit(Top,"about","About CC Player",200,0,60,23);
        Key(Top,"options","Menu and settings","\uE70D",5,5,15,14,9,"252525",Chrome,"797979",3);
        Key(Top,"minimize","Minimize","\uE921",423,5,14,14,9,"252525",Chrome,"797979",3);
        Key(Top,"close","Close","\uE8BB",441,5,14,14,9,"252525",Chrome,"797979",3);
        Slider(false,7,1,248,18,5,12,Chrome,"030303",Ink("6AA7D4"));
        Key(Bottom,"toggle","Play or pause","\uE768",7,20,28,28,14,"292929",Chrome,"797979",4);
        Key(Bottom,"stop","Stop","\uE71A",40,26,24,22,9,"292929",Chrome,"797979",4);
        Key(Bottom,"prev","Previous","\uE892",69,27,25,21,11,"292929",Chrome,"797979",4);
        Key(Bottom,"next","Next","\uE893",94,27,25,21,11,"292929",Chrome,"797979",4);
        Key(Bottom,"fullscreen","Full screen","\uE740",130,30,20,18,10,"292929",Chrome,"797979",4);
        Key(Bottom,"mute","Mute","\uE767",151,19,19,17,10,"292929");
        Slider(true,155,32,73,18,5,12,Chrome,"202020",Ink("656565"));
        Key(Bottom,"open","Open files","\u23CF",235,30,19,18,11,"292929",Chrome,"797979",4,"Segoe UI Symbol");
        Panel(Bottom,262,5,1,46,Ink("ADADAD"));
        Panel(Bottom,270,6,183,42,Shade("91C7EF","BEDFF8","E1F1F7"),"607686",5);
        var t=Label(Bottom,"",275,6,175,14,9.5,"152C44",false,TextAlignment.Left);
        var time=Label(Bottom,"",275,19,174,14,10,"162E49",false,TextAlignment.Left);
        var len=Label(Bottom,"",275,32,174,14,10,"162E49",false,TextAlignment.Left);
        Hit(Bottom,"list","Show playlist",271,6,182,42);
        _refresh.Add(s=>{
            t.Text=s.Status.Length>0?s.Status:s.Active?s.Title:"";
            time.Text=s.Elapsed+"    (Current time)";
            len.Text=s.Duration+"    (Total time)";
        });
    }

    internal Grid Thumbnail()
    {
        var panel=new Grid {Width=Width,Height=_id switch
        {
            "classic"=>544, "divx"=>322, "dvd"=>870, _=>540 + Top.Height + Bottom.Height
        }};
        panel.RowDefinitions.Add(new(){Height=GridLength.Auto});
        panel.RowDefinitions.Add(new());
        panel.RowDefinitions.Add(new(){Height=GridLength.Auto});
        Resize(Width);
        var art=new CinemaFace {SkinId=_id};
        Grid.SetRow(art,1);Grid.SetRow(Transport,2);
        panel.Children.Add(Header);panel.Children.Add(art);panel.Children.Add(Transport);
        return panel;
    }
}
