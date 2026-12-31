using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestControls400(string dir)
    {
        Check(MainWindow.ParseTime("1:02:03",4000000,out long t) && t==3723000 &&
            MainWindow.ParseTime("63:04",4000000,out t) && t==3784000 &&
            MainWindow.ParseTime("4",6000,out t) && t==4000 && !MainWindow.ParseTime("60:60",4000000,out _) &&
            !MainWindow.ParseTime("-1",5000,out _) && !MainWindow.ParseTime("6",6000,out _) &&
            !MainWindow.ParseTime("1::3",999999,out _), "typed seek accepts hours, minutes and seconds and rejects invalid times");

        string folder = Directory.CreateDirectory(Path.Combine(dir,"episodes")).FullName;
        string source = Path.Combine(folder,"Part 2.avi");
        File.Copy(Path.Combine(dir,"sample.avi"),source);
        File.WriteAllText(Path.Combine(folder,"Part 10.mkv"),"");
        File.WriteAllText(Path.Combine(folder,"Part 1.mp4"),"");
        File.WriteAllText(Path.Combine(folder,"track.wav"),"");
        var home = new MainWindow(true) { ShowInTaskbar=false, ShowActivated=false, Left=-5000, Top=-5000,
            WindowStartupLocation=WindowStartupLocation.Manual };
        try
        {
            home.Show();
            home.PreviewSkins(new("modern","modern"));
            home.PlaybackOptions.QueueFolder=true;
            home.PlaybackOptions.EdgeSeek=true;
            home.PlaybackOptions.WheelStep=9;
            home.Volume.Value=50;
            Check(Wheel(home.Stage,120) && home.Volume.Value==59,"configured wheel step");
            home.Import([source],true);
            var engine=home.VideoEngine!;
            WaitFor(()=>engine.HasVideo && engine.Seekable && home.Timeline.IsEnabled);
            Check(home.Queue.SelectedIndex==1 && home.Queue.Items.Cast<MediaItem>().Select(m=>m.Title)
                .SequenceEqual(["Part 1","Part 2","Part 10"]), "queue videos in natural order and start the clicked file");
            void Click(RoutedEvent ev, int count)
            {
                var e=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left) { RoutedEvent=ev };
                typeof(MouseButtonEventArgs).GetProperty(nameof(e.ClickCount))!.SetValue(e,count);
                home.Stage.RaiseEvent(e);
            }
            Click(UIElement.MouseLeftButtonDownEvent,1);
            Click(UIElement.MouseLeftButtonUpEvent,1);
            WaitFor(()=>engine.State==PlaybackState.Paused,3000);
            Check(engine.State==PlaybackState.Paused,"one video click pauses playback");
            home.PictureWheel(120,true);
            home.PictureWheel(-120,false);
            engine.Seek(3000);
            WaitFor(()=>engine.Time>=2700);
            Click(UIElement.MouseLeftButtonDownEvent,1);
            Click(UIElement.MouseLeftButtonUpEvent,1);
            home.StageDouble(.12);
            long started=Environment.TickCount64;
            WaitFor(()=>engine.Time<400 && Environment.TickCount64-started>1050,3000);
            Check(engine.State==PlaybackState.Paused,"edge double-click seeks back, cancels the pending single click and preserves pause");
            home.Import([source],true);
            Check(home.Queue.Items.Count==3 && home.Queue.SelectedIndex==1,"reopening a folder video avoids duplicate items");
            home.SkinCommand("stop");
            var audio=home.SoundDialog();
            audio.ShowActivated=false;
            audio.ShowInTaskbar=false;
            audio.WindowStartupLocation=WindowStartupLocation.Manual;
            audio.Left=-5000; audio.Top=-5000;
            audio.Show();
            Render(audio,"sound");
            Check(audio.ActualWidth>0 && audio.ActualHeight>0,"render the pro audio and output panel");
            audio.Close();
        }
        finally { home.Close(); }
    }

    private sealed class SilentStereo : IStereoSink
    {
        public int Queued => 0;
        internal int Frames;
        public bool Write(short[] data,int count) { Interlocked.Add(ref Frames,count/2); return true; }
        public void Pause(bool paused) { }
        public void Flush() { }
        public void Dispose() { }
    }

    private sealed class LyricsExample : HttpMessageHandler
    {
        internal string? Query;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken cancel)
        {
            Query=req.RequestUri?.Query;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("""{"syncedLyrics":"[00:00.01]Fixture A\n[00:01.20]Fixture B"}""")
            });
        }
    }

    private static void TestSound(string dir)
    {
        static double Response(SoundProfile p,double hz)
        {
            var pcm=new short[48000];
            for (int i=0;i<24000;i++) pcm[2*i]=(short)(4000*Math.Sin(2*Math.PI*hz*i/48000));
            new StereoProcessor(p).Render(pcm,100);
            return Math.Sqrt(pcm.Skip(24000).Average(v=>(double)v*v))/2000;
        }
        for (int i=0;i<31;i++)
        {
            var eq=new SoundProfile { Enabled=true };
            eq.Bands[i]=6;
            double r=Response(eq,SoundProfile.Centers[i]);
            if (r is <1.90 or >2.10) throw new InvalidDataException($"Band {i} response {r}.");
        }
        Check(Response(new(){ Enabled=true,Bass=6 },38)>1.8 &&
              Response(new(){ Enabled=true,Treble=6 },15000)>1.8 &&
              Response(new(){ Enabled=true,Speech=true },2200)>1.5,
            "31 independent center gains, low and high shelves and dialogue filter");
        short[] frame=[31000,31000,-31000,-31000];
        new StereoProcessor(new(){Enabled=true,Night=true,Balance=-100}).Render(frame,100);
        Check(frame[0] is >0 and <18000 && frame[1]==0 && frame[2]<0 && frame[3]==0,"night limiter and stereo balance");
        var path=Path.Combine(dir,"sound.json");
        var prefs=new PlayerData {WheelStep=12,EdgeSeek=true,QueueFolder=true,OnlineLyrics=true,
            ProSound=new(){Enabled=true,Bass=99,Speech=true,Output="test",Bands=[5]} };
        Check(prefs.Save(path) && PlayerData.Load(path) is { WheelStep:12,EdgeSeek:true,QueueFolder:true,OnlineLyrics:true,
            ProSound:{ Enabled:true,Bass:12,Speech:true,Output:"test",Bands.Length:31 } }, "save and validate sound and gesture preferences");
        var lyrics=new LyricsExample();
        using var http=new HttpClient(lyrics);
        var tags=new Song(Path.Combine(dir,"private.wav"),"Fixture","Unit test","Unit album","",0);
        var dest=TimedLyrics.Cache(tags.Path,dir);
        Check(Task.Run(()=>TimedLyrics.Fetch(http,tags,4,dest,default)).GetAwaiter().GetResult() &&
            Lyric.Read(dest).Length==2 && lyrics.Query=="?artist_name=Unit%20test&track_name=Fixture&duration=4",
            "timed lyrics use metadata only and cache valid cues from a fake endpoint");

        var host=new VideoSurface();
        var screen=new Window { Content=host, ShowInTaskbar=false,ShowActivated=false,Left=-5000,Top=-5000,Width=220,Height=140 };
        try
        {
            screen.Show();
            var output=new SilentStereo();
            using var player=new PlaybackEngine(host.Handle,true);
            Check(player.EnableSound(new(){Enabled=true,Speech=true},output) &&
                player.Play(MediaFiles.Expand([Path.Combine(dir,"sample.wav")]).Single()),"connect stereo processor to LibVLC");
            WaitFor(()=>Volatile.Read(ref output.Frames)>2400);
            player.Pause(true);
            WaitFor(()=>player.State==PlaybackState.Paused);
            player.Seek(1200);
            player.Volume(40,false);
            player.Pause(false);
            int frames=Volatile.Read(ref output.Frames);
            WaitFor(()=>Volatile.Read(ref output.Frames)>frames+480);
            player.Stop();
            Check(!player.StereoFailed,"process live native PCM callbacks across pause, seek and stop");
            if (WaveStereo.Devices().Count>1)
            {
                using var device=new WaveStereo("");
                Check(device.Write(new short[960],960),"Windows output accepts a 10 ms silent buffer");
            }
        }
        finally { screen.Close(); }
    }
}
