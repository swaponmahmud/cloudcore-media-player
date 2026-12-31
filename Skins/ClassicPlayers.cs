using System.Windows;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

internal sealed partial class FreshDeck
{
    // Hardware-style Walkman, deliberately separate from the orange phone deck.
    private void Cassette()
    {
        var shell=Fade("#FCFCFC","#D7DADD","#C4C9CD","#F0F1F1","#90989D");
        var dark=Fade("#34383B","#20252A","#171B20","#2E3135");
        var steel=Fade("#EEF1F3","#A1A8AC","#D8DBDE","#9BA2A8");
        const string print="#232B31";
        Background=Paint("#0F1317");
        Box(2,2,596,362,shell,16,"#60686E");
        Box(8,7,584,352,Brushes.Transparent,12,"#96FFFFFF");
        Text(22,28,107,24,"SONY",print,false,true,"Georgia");
        Text(119,29,200,13,"STEREO CASSETTE PLAYER",print,false,true);
        Hit(18,10,95,35,"about","About CC Player");
        Icon(404,27,33,32,"options",16,print);
        Icon(444,27,33,32,"settings",16,print);
        Icon(484,27,33,32,"list",16,print);
        Icon(529,27,32,32,"minimize",14,print);
        Icon(565,27,32,32,"close",14,print);
        Box(17,52,566,220,dark,12,"#7A8287");
        Box(29,65,370,193,Fade("#0A1017","#25323A"),9,"#576068");
        Box(39,75,350,37,Paint("#E8E7E1"),3);
        Live(48,93,332,15,s=>s.Status!=""?s.Status:s.Title,print,false,true);
        Box(39,114,350,7,Paint("#F28F36"));
        Box(39,124,350,3,Paint("#BC6430"));
        Box(41,133,346,81,Fade("#0C1116","#151B1F"),6,"#596168");
        void Spool(int cx,bool left)
        {
            Ring(cx,174,74,Paint("#2B363E"),"#7E858A");
            var tape=Put(new System.Windows.Shapes.Ellipse { Fill=Paint("#070B0E") },cx-34,140,68,68);
            Ring(cx,174,35,steel,"#282D31");
            Ring(cx,174,19,Paint("#12171C"));
            var spokes=Enumerable.Range(0,6).Select(_=>Box(cx,174,5,5,Paint("#141C21"),2)).ToArray();
            _refresh.Add(s=>
            {
                double progress=Math.Clamp(s.Progress,0,1);
                double r=19+15*(left?1-progress:progress);
                tape.Width=tape.Height=r*2;
                SetLeft(tape,cx-r);SetTop(tape,174-r);
                for(int i=0;i<6;i++)
                {
                    double angle=i*Math.PI/3+progress*460;
                    SetLeft(spokes[i],cx-2.5+13*Math.Cos(angle));
                    SetTop(spokes[i],171.5+13*Math.Sin(angle));
                }
            });
        }
        Spool(102,true);
        Spool(326,false);
        Box(152,151,124,44,Paint("#181E23"),4,"#434A4F");
        Live(155,166,118,17,s=>s.Elapsed,"#F1AE64",true,true,"Consolas");
        Live(155,184,118,10,s=>s.Playing?"▶    PLAY":s.Active?"Ⅱ    PAUSE":"■    STOP","#DEE5E8",true,true);
        Meter(54,234,320,false,"#566069");
        Sleeve(419,71,144,"#35434F","#1F282D");
        Text(412,237,156,19,"WALKMAN","#F3F7F8",true,true,"Arial");
        for(int i=0;i<3;i++) Box(433+22*i,252,18,3,Paint(new[]{"#FFB744","#FC842A","#F25B20"}[i]));
        Box(16,284,359,64,Paint("#555F66"),8,"#29323A");
        string[] commands=["prev","toggle","next","stop","open"];
        for(int i=0;i<commands.Length;i++)
        {
            int x=20+i*70;
            var face=i==1?Fade("#FFC163","#FA8E2A","#D76B23"):shell;
            Box(x,288,67,55,face,5,"#111D25");
            for(int j=0;j<3;j++) Box(x+9,331+j*2,49,1,Paint("#55232C32"));
            Icon(x+33,310,65,52,commands[i],20,print);
        }
        Box(389,283,192,66,dark,8,"#6A747C");
        Icon(411,301,34,27,"mute",15);
        Meter(439,301,123,true,"#697076");
        Icon(412,331,38,25,"shuffle",15);
        Icon(459,331,38,25,"repeat",15);
        Icon(508,331,38,25,"eq",15);
        Icon(556,331,38,25,"list",15);
    }
}

internal sealed partial class MovieControls
{
    private void Royale()
    {
        Bars(76,88,Shade("3C81EC","1449B7","214CA9"),Shade("ABC4E8","6397D4","3B70BD","214F9D"));
        var glass=Shade("F8FFFF","C9EBFF","76ACE5","9CE6FC");
        var knob=Shade("FFFFFF","C2E0F6","87BDE9");
        Panel(Top,3,3,954,34,Shade("83C3FC","4487DF","1D56BB","4D87D8"),"A6DBFF",5);
        Key(Top,"options","CC Player menu","\uE768",10,8,24,24,11,"FFFFFF",Shade("FFC157","FF731D"),"ABEEFF",13);
        Label(Top,"Windows Media Player",43,2,239,35,16,"FFFFFF",true,TextAlignment.Left);
        Title(270,2,550,35,"D5EBFF");
        WindowButtons("FFFFFF",true);
        Panel(Top,0,37,960,39,Shade("A8CFF9","7EADE1","4886C7","376DB4"));
        Key(Top,"prev","Previous","\uE72B",10,42,28,27,15,"0F3B75",glass,"285A9E",15);
        Key(Top,"next","Next","\uE72A",41,42,28,27,15,"0F3B75",glass,"285A9E",15);
        string[] titles=["Now Playing","Library","Open","Music","Tools"];
        string[] keys=["controls","list","files","music","tools"];
        for(int i=titles.Length-1;i>=0;i--)
        {
            int x=82+i*129;
            Shape(Top,"M0,34 Q12,25 14,8 Q16,0 27,0 H114 Q124,0 126,9 Q128,24 144,34Z",x,41,147,35,
                i==0?Shade("FFFFFF","D5F1FF","B3D9FA"):Shade("72A9EB","275FAF","063887"),"2D5F9A");
            Key(Top,keys[i],titles[i],titles[i]+"  ▾",x+10,41,127,34,14,i==0?"083574":"FFFFFF",font:"Tahoma",bold:i==0);
        }
        Key(Top,"video","Open video","\uE8B2",755,40,35,34,17,"FFFFFF");
        Key(Top,"captions","Subtitles","\uE7F0",794,40,35,34,18,"FFFFFF");
        Key(Top,"settings","Settings","\uE713",834,40,35,34,17,"FFFFFF");
        Key(Top,"list","Playlist","\uE90B",873,40,35,34,17,"FFFFFF");
        Key(Top,"about","About CC Player","\uE897",913,40,35,34,16,"FFFFFF");
        Panel(Bottom,0,0,960,25,Shade("2F639E","14498A","063274"),"3475C1");
        var status=Label(Bottom,"",13,1,592,24,13,"E7F7FF",false,TextAlignment.Left);
        _refresh.Add(s=>status.Text=s.Status!=""?s.Status:s.Title);
        Clock(760,1,184,24,"FFFFFF");
        Slider(false,7,21,946,20,6,14,knob,"2C5588",Shade("CEFFBA","8FD641"));
        Panel(Bottom,76,46,217,33,Shade("6597D0","E2F0F9"),"285D99",16);
        GlassPlay(12,35,52,"56D1FF","1C4CAA","143C7C");
        Key(Bottom,"stop","Stop","\uE71A",79,48,44,29,12,"174588",glass,"275BAA",15);
        Key(Bottom,"prev","Previous","\uE892",125,48,54,29,15,"174588",glass,"275BAA",15);
        Key(Bottom,"next","Next","\uE893",179,48,54,29,15,"174588",glass,"275BAA",15);
        Key(Bottom,"mute","Mute","\uE767",240,48,49,29,16,"174588",glass,"275BAA",15);
        Slider(true,303,45,110,35,7,14,knob,"143B76",Shade("EEFFBB","8BDE3B"));
        ModeButtons(434,45,"D4F3FF","B7FF67");
        Key(Bottom,"open","Open files","\uE8E5",739,44,38,35,17,"F6FFFF");
        Key(Bottom,"eq","Equalizer","\uE9E9",781,44,38,35,17,"F6FFFF");
        Key(Bottom,"audio","Audio tracks","\uE8D6",823,44,38,35,17,"F6FFFF");
        Key(Bottom,"options","More options","\uE712",865,44,38,35,17,"F6FFFF");
        Key(Bottom,"fullscreen","Full screen","\uE740",907,44,38,35,18,"F6FFFF");
    }
}
