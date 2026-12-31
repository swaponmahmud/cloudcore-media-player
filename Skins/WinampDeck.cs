using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace CloudCoreMediaPlayer;

// A 2x, fixed-coordinate version of the three classic stacked windows.
// The visual surface and the control bounds scale together in the host Viewbox.
internal sealed class WinampDeck : Canvas
{
    private readonly Action<string, double> _send;
    private DeckState? _state;
    private DrawingGroup? _plates;
    private FrameworkElement? _hot;
    private bool _pressed, _syncing;
    private int _first, _phase;
    private const int Rows = 6;
    private static readonly int[] Faders = [49, 123, 159, 195, 231, 267, 303, 339, 375, 411, 447];
    private static readonly string[] Hz = ["PREAMP","60","170","310","600","1K","3K","6K","12K","14K","16K"];
    private static readonly string[] Transport = ["prev", "play", "pause", "stop", "next"];
    private static readonly string[] Tips = ["Previous", "Play", "Pause", "Stop", "Next"];
    private static readonly string[] Icons = ["\uE892","\uE768","\uE769","\uE71A","\uE893"];
    private static readonly Brush Green = ColorBrush(0x1BFD24), Snow = ColorBrush(0xF4F5FF);
    private static readonly Brush Black = ColorBrush(0x040409), Dark = ColorBrush(0x232335);
    private static readonly Brush Grey = ColorBrush(0x797B9C), Steel = ColorBrush(0x9A9DAE);
    private static readonly Brush Yellow = ColorBrush(0xFAEF80);
    private static readonly Brush Key = Gloss(0xE4E8EC,0xBEC3CD,0x9C9EAA);
    private static readonly Brush PanelFace = Gloss(0x54577E,0x333352,0x23243D);
    private static readonly Brush Rail = Gloss(0xB5AB5A,0xFFFF6A,0xADA554);
    private static readonly Brush Grab = Gloss(0xFFFE9C,0xCBB862,0x867941);

    internal WinampDeck(Action<string, double> send)
    {
        _send = send;
        Width = 500; Height = 632;
        ClipToBounds = true;
        Background = Black;
        UseLayoutRounding = false;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        KeyZone(5,2,33,24,"settings","Settings");
        KeyZone(438,2,19,23,"minimize","Minimize");
        KeyZone(457,2,19,23,"maximize","Maximize or restore");
        KeyZone(476,2,21,23,"close","Close");
        KeyZone(18,39,170,79,"open","Open media");
        KeyZone(195,39,289,28,"open","Open files");
        KeyZone(199,71,230,27,"options","Playback options and About");
        KeyZone(431,71,52,27,"mute","Mute or unmute");
        SliderZone(195,101,107,27,"volume","Volume",false);
        KeyZone(311,103,80,24,"mute","Mute or unmute");
        KeyZone(397,103,44,24,"eq","Equalizer");
        KeyZone(442,103,43,24,"list","Playlist");
        SliderZone(26,129,450,25,"seek","Seek",false);
        for (int i=0; i<5; i++) KeyZone(29+41*i,158,41,37,Transport[i],Tips[i]);
        KeyZone(246,159,43,35,"open","Open files");
        KeyZone(298,161,85,31,"shuffle","Shuffle");
        KeyZone(383,161,48,31,"repeat","Repeat");
        KeyZone(443,154,44,45,"options","Options and About");
        KeyZone(454,215,20,22,"eq","Equalizer");
        KeyZone(475,215,22,22,"eqreset","Reset equalizer");
        KeyZone(27,244,47,22,"eqtoggle","Enable or bypass equalizer");
        KeyZone(74,244,57,22,"eqreset","Reset all bands");
        KeyZone(387,244,87,22,"eq","Equalizer presets");
        for (int i=0; i<Faders.Length; i++)
            SliderZone(Faders[i]-15,272,30,125,i==0 ? "preamp" : "band"+(i-1), i==0 ? "Preamp" : Hz[i]+" Hz",true);

        KeyZone(454,424,20,24,"list","Show or hide playlist");
        KeyZone(475,424,22,24,"options","Playlist options");
        for (int i=0; i<Rows; i++)
        {
            int row=i;
            var target=KeyZone(19,458+17*i,447,17,"select","Play track "+(i+1), () =>
            {
                int index=_first+row;
                if (index<(_state?.Items.Length??0)) _send("select", index);
                else if (_state?.Items.Length is null or 0) _send("open",0);
            });
            target.MouseWheel += (_,e)=> { Scroll(_first-Math.Sign(e.Delta)*3); e.Handled=true; };
        }
        SliderZone(467,457,20,107,"scroll","Scroll playlist",true);
        KeyZone(19,574,52,40,"open","Add files");
        KeyZone(71,574,51,40,"remove","Remove current file",()=>_send("remove",_state?.Index??-1));
        KeyZone(122,574,53,40,"folder","Add folder");
        KeyZone(175,574,52,40,"clear","Clear playlist");
        KeyZone(234,573,169,23,"list","Playlist");
        for (int i=0; i<5; i++) KeyZone(233+20*i,598,20,21,Transport[i],Tips[i]);
        KeyZone(334,598,68,21,"open","Open files");
        KeyZone(414,573,52,41,"save","Save playlist");
        KeyZone(468,571,22,23,"up","Scroll up",()=>Scroll(_first-1));
        KeyZone(468,594,22,22,"down","Scroll down",()=>Scroll(_first+1));
    }

    private void Scroll(int position)
    {
        _first=Math.Clamp(position,0,Math.Max(0,(_state?.Items.Length??0)-Rows));
        InvalidateVisual();
    }

    private T Place<T>(T target, double x,double y,double width,double height,string action,string tip) where T:Control
    {
        target.Width=width; target.Height=height;
        target.Tag=action; target.ToolTip=tip; target.Cursor=Cursors.Hand;
        target.Background=Brushes.Transparent;
        // Native controls provide accessibility, hit testing, capture and commands.
        // Their visual states are drawn in the same coordinate system as the panel.
        target.Opacity=0;
        target.Focusable=false;
        AutomationProperties.SetName(target,tip);
        SetLeft(target,x); SetTop(target,y);
        WindowChrome.SetIsHitTestVisibleInChrome(target,true);
        target.MouseEnter+=(_,_)=>{_hot=target; InvalidateVisual();};
        target.MouseLeave+=(_,_)=>{_hot=null; InvalidateVisual();};
        target.PreviewMouseLeftButtonDown+=(_,_)=>{_pressed=true; InvalidateVisual();};
        target.LostMouseCapture+=(_,_)=>{_pressed=false; InvalidateVisual();};
        Children.Add(target);
        return target;
    }

    private Button KeyZone(double x,double y,double w,double h,string action,string tip,Action? callback=null)
    {
        var button=Place(new Button(),x,y,w,h,action,tip);
        button.Click+=(_,_)=>{if(callback!=null)callback(); else _send(action,0);};
        return button;
    }

    private void SliderZone(int x,int y,int w,int h,string action,string tip,bool vertical)
    {
        bool eq=action.StartsWith("band",StringComparison.Ordinal)||action=="preamp";
        var bar=Place(new Slider { Minimum=eq?-12:0, Maximum=eq?12:1,
            Orientation=vertical?Orientation.Vertical:Orientation.Horizontal }, x,y,w,h,action,tip);
        bar.Cursor=vertical?Cursors.SizeNS:Cursors.SizeWE;
        void Change(MouseEventArgs e)
        {
            var p=e.GetPosition(bar);
            double v=Math.Clamp(vertical ? (p.Y-9)/(h-18) : (p.X-9)/(w-18),0,1);
            if (action=="scroll") {Scroll((int)Math.Round(v*Math.Max(0,(_state?.Items.Length??0)-Rows)));return;}
            bar.Value=eq?Math.Round(12-24*v):v;
        }
        bar.ValueChanged+=(_,e)=>{if(!_syncing && action!="scroll") _send(action,e.NewValue);};
        bar.PreviewMouseLeftButtonDown+=(_,e)=>{e.Handled=true; bar.CaptureMouse(); Change(e);};
        bar.PreviewMouseMove+=(_,e)=>{if(bar.IsMouseCaptured){e.Handled=true; Change(e);}};
        bar.PreviewMouseLeftButtonUp+=(_,e)=>{e.Handled=true; if(bar.IsMouseCaptured){Change(e); bar.ReleaseMouseCapture();}};
    }

    internal void Update(DeckState s)
    {
        var old=_state; _state=s;
        if(old?.Index!=s.Index && s.Index>=0 && (s.Index<_first || s.Index>=_first+Rows))
            _first=s.Index-Rows/2;
        if (s.Playing) _phase=(_phase+1)%79;
        Scroll(_first);
        _syncing=true;
        try
        {
            foreach (var bar in Children.OfType<Slider>())
            {
                if (bar.IsMouseCaptured) continue;
                bar.Value=(string)bar.Tag switch
                {
                    "preamp"=>s.Preamp, "seek"=>s.Progress, "volume"=>s.Volume,
                    "scroll"=>(double)_first/Math.Max(1,s.Items.Length-Rows),
                    string key when key.StartsWith("band",StringComparison.Ordinal) && key[4]-'0'<s.Bands.Length=>s.Bands[key[4]-'0'],
                    _=>0
                };
            }
        }
        finally { _syncing=false; }
    }

    private static Color ColorOf(int rgb)=>Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    private static Brush ColorBrush(int rgb)
    {
        var b=new SolidColorBrush(ColorOf(rgb)); b.Freeze(); return b;
    }
    private static Brush Gloss(int start,int middle,int end)
    {
        var b=new LinearGradientBrush(ColorOf(start),ColorOf(end),90);
        b.GradientStops.Add(new GradientStop(ColorOf(middle),.52)); b.Freeze(); return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_plates==null)
        {
            _plates=new DrawingGroup();
            using (var layer=_plates.Open()) new Paint(layer,dpi).Chassis();
            _plates.Freeze();
        }
        dc.DrawDrawing(_plates);
        new Paint(dc,dpi).Display(_state,_phase,_first);
        if (_hot!=null)
        {
            dc.DrawRectangle(_pressed ? Press : Hover, null, new Rect(GetLeft(_hot), GetTop(_hot), _hot.Width, _hot.Height));
        }
    }
    private static readonly Brush Hover=new SolidColorBrush(Color.FromArgb(26,255,255,220));
    private static readonly Brush Press=new SolidColorBrush(Color.FromArgb(65,0,0,0));

    private sealed class Paint(DrawingContext dc, double dpi)
    {
        private static readonly Typeface Small = new("Tahoma");
        private static readonly Typeface Bold = new(new FontFamily("Arial"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        private static readonly Typeface Mono = new("Consolas");
        private static readonly Typeface Icon = new("Segoe MDL2 Assets");
        private void Box(double x,double y,double w,double h,Brush ink)
        {
            if(w>0 && h>0) dc.DrawRectangle(ink,null,new Rect(x,y,w,h));
        }
        private void Label(string text,double x,double y,double w,double h,double size,Brush ink,Typeface? face=null,bool left=false)
        {
            if(string.IsNullOrWhiteSpace(text))return;
            var f=new FormattedText(text.Replace('\r',' ').Replace('\n',' '),CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, face??Bold,size,ink,dpi)
                { MaxTextWidth=w, MaxLineCount=1, Trimming=TextTrimming.CharacterEllipsis,
                  TextAlignment=left?TextAlignment.Left:TextAlignment.Center };
            dc.PushClip(new RectangleGeometry(new Rect(x,y,w,h)));
            dc.DrawText(f,new Point(x,y+(h-f.Height)/2));
            dc.Pop();
        }
        private void Rim(int x,int y,int w,int h,Brush fill,bool down=false,int t=2)
        {
            Box(x,y,w,h,Black); Box(x+1,y+1,w-2,h-2,down?Steel:Dark);
            Box(x+1,y+1,w-2-t,h-2-t,down?Black:Snow);
            Box(x+t+1,y+t+1,w-2-2*t,h-2-2*t,fill);
        }
        private void ButtonKey(int x,int y,int w,int h,string label,double fs=12,Typeface? face=null)
        {
            Rim(x,y,w,h,Key);
            Label(label,x+2,y,w-4,h,fs,Dark,face);
        }
        private void Section(int y,int h,string title, int left)
        {
            Box(0,y,500,h,Black); Box(2,y+2,496,h-4,Grey); Box(4,y+4,492,h-8,Dark);
            Box(6,y+5,488,h-13,PanelFace); Box(6,y+h-9,488,2,Black);
            Box(7,y+4,486,21,Gloss(0x28293B,0x151522,0x25283D));
            int start=title=="WINAMP"?39:11, end=title=="WINAMP"?433:451;
            foreach(int top in new[]{y+10,y+15})
            {
                Box(start,top,left-start,3,Grab); Box(500-left,top,end-(500-left),3,Grab);
            }
            Label(title,left+1,y+4,498-2*left,21,15,Snow);
            if(y==0)
            {
                Label("\uE713",6,4,25,20,16,Yellow,Icon);
                ButtonKey(440,6,16,16,"\uE921",10,Icon);
            }
            ButtonKey(458,y+6,16,16,"\uE922",10,Icon);
            ButtonKey(476,y+6,16,16,"\uE8BB",10,Icon);
        }
        internal void Chassis()
        {
            Section(0,211,"WINAMP",198);
            Section(211,210,"WINAMP EQUALIZER",161);
            Section(421,211,"WINAMP PLAYLIST",167);
            Rim(14,34,176,87,Black,true);
            Label("O",20,43,12,13,10,Grey); Label("A",20,56,12,13,10,Grey);
            Label("I",20,69,12,13,10,Grey); Label("D",20,82,12,13,10,Grey); Label("V",20,95,12,13,10,Grey);
            Rim(193,38,295,30,Black,true);
            Rim(196,72,41,24,Black,true);
            Rim(278,72,38,24,Black,true);
            Label("kbps",239,72,38,24,13,Snow);
            Label("kHz",317,72,32,24,13,Snow);
            Label("MONO",353,74,54,20,11,Grey);
            Rim(195,108,107,16,Dark,true);
            Rim(311,108,77,16,Black,true);
            Box(315,113,69,6,ColorBrush(0x288436));
            Rim(337,107,22,18,Key);
            ButtonKey(397,105,43,21,"EQ");
            ButtonKey(440,105,44,21,"PL");
            Box(401,112,5,6,Green); Box(444,112,5,6,Green);
            Rim(26,130,450,20,Dark,true);
            for(int i=0;i<5;i++) ButtonKey(29+41*i,159,41,35,Icons[i],20,Icon);
            ButtonKey(246,161,43,30,"\uE898",16,Icon);
            ButtonKey(298,163,85,25,"   SHUFFLE",12);
            ButtonKey(383,163,48,25,"  \uE8EE",14,Icon);
            Label("\uE945",443,156,44,43,30,Yellow,Icon);

            ButtonKey(27,244,47,21,"   ON");
            ButtonKey(74,244,57,21,"RESET",11);
            ButtonKey(387,244,87,21,"PRESETS",11);
            Rim(155,242,210,23,Dark,true);
            Box(159,253,201,1,Grey);
            for(int i=0;i<10;i++) Box(165+21*i,245,1,16,Grey);
            Label("+12 dB",65,272,47,19,11,Snow);
            Label("0 dB",69,325,39,19,11,Snow);
            Label("-12 dB",65,380,47,19,11,Snow);
            Box(20,333,48,2,Grey); Box(109,333,366,2,Grey);
            for(int i=0;i<Faders.Length;i++)
            {
                int x=Faders[i]; Box(x-5,279,10,112,Black); Box(x-3,281,6,108,Rail);
                Label(Hz[i],x-(i==0?38:16),392,i==0?76:32,19,12,Snow);
            }
            Rim(15,451,454,117,Black,true);
            Rim(469,453,16,112,Dark,true);
            string[] keys={"ADD","REM","ADD","CLR"};
            for(int i=0;i<4;i++)
            {
                int x=19+i*52;
                Rim(x,575,49,37,Key);
                Label(keys[i],x+2,578,45,15,12,Dark);
                Label(i==2?"DIR":i==3?"LIST":"FILE",x+2,592,45,15,12,Dark);
            }
            Rim(232,573,174,25,Black,true); Rim(333,598,73,22,Black,true);
            for(int i=0;i<5;i++) Label(Icons[i],233+20*i,598,20,21,13,Yellow,Icon);
            Rim(414,575,49,37,Key);
            Label("SAVE",416,578,45,15,12,Dark); Label("LIST",416,592,45,15,12,Dark);
            Label("\uE70E",468,573,22,22,14,Snow,Icon); Label("\uE70D",468,594,22,22,14,Snow,Icon);
        }
        private static readonly int[] Lit=[63,6,91,79,102,109,125,7,127,111];
        private static readonly Brush Orange=ColorBrush(0xF78627), Red=ColorBrush(0xFD3324), Dull=ColorBrush(0x103318);
        private static readonly Brush Highlight=ColorBrush(0x182C9C);
        private void Time(string time)
        {
            if(time.Length>5){Label(time,62,42,119,36,23,Green,Mono);return;}
            double x=67;
            foreach(char c in time)
            {
                if(c==':'){ Box(x+1,54,4,4,Green); Box(x+1,65,4,4,Green); x+=10; continue; }
                int mask=c>='0' && c<='9' ? Lit[c-'0'] : 64;
                Brush Digit(int bit)=>(mask & bit)>0 ? Green:Dull;
                Box(x+3,46,15,2,Digit(1)); Box(x+19,48,2,10,Digit(2));
                Box(x+19,61,2,10,Digit(4)); Box(x+3,72,15,2,Digit(8));
                Box(x,61,2,10,Digit(16)); Box(x,48,2,10,Digit(32));
                Box(x+3,59,15,2,Digit(64));
                x+=26;
            }
        }
        private static string Numeric(string? value)
        {
            if(string.IsNullOrWhiteSpace(value)) return "--";
            var token=value.Split(' ')[0];
            return token.Length<=4 ? token : token[..4];
        }
        internal void Display(DeckState? s,int phase,int first)
        {
            bool playing=s?.Playing==true, active=s?.Active==true;
            double volume=(s?.Muted==true)?0:Math.Clamp(s?.Volume??.75,0,1);
            int index=s?.Index??-1;
            string[] items=s?.Items??[];
            string title=active || index>=0 ? $"{index+1}. {s?.Title}" : "CC PLAYER  -  OPEN FILES";
            string elapsed=string.IsNullOrEmpty(s?.Elapsed)?"00:00":s.Elapsed;
            Label(playing?"\uE768":active?"\uE769":"\uE71A",35,46,26,27,17,Green,Icon);
            Time(elapsed);
            // Decorative playback lights. No decoder or audio capture session is opened.
            for(int i=0;i<36;i++)
            {
                double t=phase*.31+i*.65;
                int height=playing ? (int)(3.9+Math.Sin(t)*1.5+1.7*Math.Cos(.48*t)+1.8*Math.Sin(t*2.67)) : 1;
                for(int j=0;j<Math.Max(1,height);j++) Box(38+i*4,105-3*j,3,2,j>=6?Red:j>=4?Orange:j>=2?Yellow:Green);
                if(playing) Box(38+i*4,101-3*height,3,2,Steel);
            }
            Label(string.IsNullOrWhiteSpace(s?.Status) ? title : s.Status,202,42,278,21,15,Green,Mono,true);
            Label(Numeric(s?.Bitrate),199,74,35,20,14,Green,Mono);
            Label(Numeric(s?.Rate),281,74,32,20,14,Green,Mono);
            Label(s?.Muted==true?"MUTED":"STEREO",408,74,77,20,12,s?.Muted==true?Orange:Green);
            Box(199,113,99*volume,6,Orange);
            Rim(195+(int)(85*volume),106,22,19,Key);
            int thumb=28+(int)(401*Math.Clamp(s?.Progress??0,0,1));
            Rim(thumb,130,45,19,Grab);
            Box(304,173,7,6,s?.Shuffle==true?Green:Black);
            Box(389,173,7,6,s?.Repeat>0?Green:Black);
            if(s?.Repeat==2)Label("1",418,166,10,18,10,Dark);
            double Gain(int i)=>Math.Clamp(i==0?s?.Preamp??0:s?.Bands is { } bands && bands.Length>=i ? bands[i-1]:0,-12,12);
            Box(32,252,7,6,s?.EqEnabled==false?Black:Green);
            for(int i=0;i<Faders.Length;i++)
            {
                int x=Faders[i], y=335-(int)Math.Round(Gain(i)*4.4);
                Rim(x-10,y-10,20,20,Key);
                Box(x-5,y-1,10,2,Dark);
                if(i>0) Box(159+20*(i-1),253-Math.Round(Gain(i)*.58),20,2,Yellow);
            }
            if(items.Length==0)
            {
                Label("Drop files here or click ADD FILE",24,459,430,18,14,Green,Mono,true);
            }
            for(int i=0;i<Rows && first+i<items.Length;i++)
            {
                int n=i+first, y=458+i*17;
                bool current=n==index;
                if(current) Box(20,y,444,17,Highlight);
                Label($"{n+1}. {items[n]}",22,y,current ? 365:440,17,14,current?Snow:Green,Mono,true);
                if(current)Label(s?.Duration??"",387,y,75,17,14,Snow,Mono);
            }
            int top=457+(int)(79.0*first/Math.Max(1,items.Length-Rows));
            Rim(468,top,18,24,Grab, false,1);
            Label($"{Math.Max(0,index+1)}/{items.Length}  {s?.Duration??"00:00"}",237,575,162,20,14,Green,Mono);
            Label(elapsed,336,598,67,21,elapsed.Length>5?12:14,Green,Mono);
        }
    }
}
