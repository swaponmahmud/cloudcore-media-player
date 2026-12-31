using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestFifth(string dir)
    {
        TestAdvancedAudio(dir);
        TestVideoDrag(dir);
        TestCovers(dir);
        TestFourVideos(dir);
        TestClips(dir);
    }

    private static void TestAdvancedAudio(string dir)
    {
        var settings = new SoundProfile { Enabled=true, VocalCut=100 };
        static short[] Tone(bool centered,int frames=12000)
        {
            var output=new short[frames*2];
            for (int i=0;i<frames;i++)
            {
                output[2*i]=(short)(8000*Math.Sin(2*Math.PI*1000*i/48000));
                output[2*i+1]=(short)(centered ? output[2*i] : -output[2*i]);
            }
            return output;
        }
        var voice=Tone(true);
        var side=Tone(false);
        var cut=new StereoProcessor(settings);
        cut.Render(voice,100);
        cut.Clear();
        cut.Render(side,100);
        Check(voice.Skip(400).Max()<2300 && side.SequenceEqual(Tone(false)),
            "karaoke attenuates centered midrange but preserves the stereo difference");
        var impulse=new short[5000];
        impulse[0]=9000;
        var wide=new StereoProcessor(new(){Enabled=true,Surround=80});
        wide.Render(impulse,100);
        Check(impulse[1]<0 && impulse.Skip(1100).Any(x=>Math.Abs((int)x)>250),"virtual surround adds stereo separation and delayed reflections");
        wide.Clear();
        var clear=new short[5000];
        wide.Render(clear,100);
        Check(clear.All(x=>x==0),"seek flushes the room delay");
        var orbit=Tone(true,192000);
        new StereoProcessor(new(){Enabled=true,OrbitSeconds=4}).Render(orbit,100);
        double Power(int index,int channel)
        {
            double sum=0;
            for(int i=index-1200;i<index+1200;i++) sum+=Math.Pow(orbit[2*i+channel],2);
            return sum;
        }
        Check(Power(48000,1)>3*Power(48000,0) && Power(144000,0)>3*Power(144000,1),
            "8D motion changes the dominant ear over a measured orbit");
        var bypass=Tone(true);
        new StereoProcessor(new(){Enabled=false,Surround=95,VocalCut=100,OrbitSeconds=6}).Render(bypass,100);
        Check(bypass.SequenceEqual(Tone(true)), "disabled effects give a flat stereo path");
        settings.Output="Private output name";
        settings.OrbitSeconds=12;
        settings.Surround=64;
        settings.Bands[7]=4;
        string file=Path.Combine(dir,"preset.cceq");
        EqualizerPreset.Capture(settings).Write(file);
        var p=EqualizerPreset.Read(file,EqualizerPreset.Pro);
        Check(p.Bands.Length==31 && p.Bands[7]==4 && p.OrbitSeconds==12 && p.VocalCut==100 && p.Surround==64 &&
            !File.ReadAllText(file).Contains(settings.Output),"share 31 bands and effects without sharing the audio device");
        var classic=new EqualizerPreset(EqualizerPreset.Classic,true,[0,1,2,3,4,-2,-3,3,2,1],-4);
        classic.Write(file);
        Check(EqualizerPreset.Read(file,EqualizerPreset.Classic).Bands.SequenceEqual(classic.Bands),"classic preset file round trip");
        bool Refused()
        {
            try { EqualizerPreset.Read(file,EqualizerPreset.Pro); return false; }
            catch(Exception e) when(e is InvalidDataException or JsonException) { return true; }
        }
        Check(Refused(),"reject classic preset in 31-band editor");
        File.WriteAllText(file,JsonSerializer.Serialize(p with {VocalCut=150}));
        Check(Refused(),"reject invalid effect levels");
        File.WriteAllText(file,new string(' ',18000));
        Check(Refused(),"bound preset input size");
        string prefs=Path.Combine(dir,"advanced-profile.json");
        Check(new PlayerData {ProSound=settings,OnlineCovers=true,DragPicture=false,UhdPriority=false}.Save(prefs) &&
            PlayerData.Load(prefs) is {OnlineCovers:true,DragPicture:false,UhdPriority:false,
            ProSound:{Surround:64,OrbitSeconds:12,VocalCut:100}},"persist advanced settings");
    }

    private static void TestVideoDrag(string dir)
    {
        Check(MainWindow.DragTime(0,4000,-200,100)==0 && MainWindow.DragTime(3900,4000,200,100)==3999 &&
            MainWindow.DragTime(900000,3600000,50,100)==960000,"drag distance scales to short and long videos");
        var pixels=new byte[192*108*4];
        BitmapSource Frame()=>BitmapSource.Create(192,108,96,96,PixelFormats.Bgr32,null,pixels,192*4);
        Check(PictureTrim.Measure(Frame())==null,"ignore black frames when looking for bars");
        for(int y=12;y<96;y++)
            for(int x=6;x<186;x++) pixels[4*(y*192+x)+1]=180;
        var trim=PictureTrim.Measure(Frame());
        Check(trim is {Top:>0.1,Left:>0.02} && PictureTrim.Consensus([trim.Value,default,trim.Value]).Geometry(1920,1080)=="1800x840+60+120" &&
            PictureTrim.Consensus([trim.Value,default])==default,"crop requires matching borders across multiple frames");
        Check(MainWindow.UhdTier(3840,2160)==4 && MainWindow.UhdTier(4320,7680)==8 && MainWindow.UhdTier(1920,1080)==0,
            "detect 4K and portrait 8K without penalizing full HD");
        var home=new MainWindow(true) { Left=-5000,Top=-5000,WindowStartupLocation=WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false };
        try
        {
            home.Show();
            home.PreviewSkins(new("modern","modern"));
            var engine=home.VideoEngine!;
            home.Import([Path.Combine(dir,"sample.avi")],true);
            WaitFor(()=>engine.HasVideo && engine.Seekable && home.Timeline.IsEnabled);
            engine.Pause(true);
            WaitFor(()=>engine.State==PlaybackState.Paused);
            engine.Seek(1100);
            WaitFor(()=>Math.Abs(engine.Time-1100)<250);
            double w=home.Stage.ActualWidth;
            var start=new Point(w*.2,55);
            var end=new Point(w*.65,57);
            home.BeginPictureDrag(start);
            home.PreviewPictureDrag(end);
            Check(engine.Time<1800 && home.FinishPictureDrag(end),"drag previews first and commits on mouse release");
            WaitFor(()=>engine.Time>3000);
            home.BeginPictureDrag(end);
            home.FinishPictureDrag(start);
            WaitFor(()=>engine.Time<2000);
            Check(engine.State==PlaybackState.Paused,"drag back on paused video retains pause");
            long time=engine.Time;
            home.BeginPictureDrag(start);
            home.FinishPictureDrag(new Point(start.X+2,130));
            Check(engine.Time==time,"vertical movement does not seek");
            home.PlaybackOptions.DragPicture=false;
            home.BeginPictureDrag(start);
            home.FinishPictureDrag(end);
            Check(engine.Time==time,"optional video drag can be disabled");
            home.SetFraming("16:9");
            Check(engine.CropGeometry=="16:9","apply native crop ratio");
            home.SetFraming("Manual",new(0,.1,0,.1));
            Check(engine.CropGeometry=="320x144+0+18","crop manual top and bottom pixel counts");
            home.SetFraming("Original");
            Check(engine.CropGeometry.Length==0 && engine.State==PlaybackState.Paused,"clear the crop without restarting playback");
            var dialog=home.FramingDialog();
            dialog.ShowActivated=false;
            dialog.ShowInTaskbar=false;
            dialog.WindowStartupLocation=WindowStartupLocation.Manual;
            dialog.Left=dialog.Top=-5000;
            dialog.Show();
            Render(dialog,"crop");
            dialog.Close();
            TestUhdFiles(home,engine);
        }
        finally { home.Close(); }
    }

    private static void TestUhdFiles(MainWindow home,PlaybackEngine engine)
    {
        if (Environment.GetEnvironmentVariable("CC_PLAYER_UHD_FIXTURES") is not {Length:>0} path) return;
        home.Import([Path.Combine(path,"letterbox.mp4")],true);
        WaitFor(()=>engine.State==PlaybackState.Playing && engine.HasVideo && engine.Seekable && home.Timeline.IsEnabled);
        engine.Pause(true);
        WaitFor(()=>engine.State==PlaybackState.Paused);
        var scan=home.DetectBarsAsync();
        WaitFor(()=>scan.IsCompleted,17000);
        scan.GetAwaiter().GetResult();
        Check(engine.CropGeometry.StartsWith("640x",StringComparison.Ordinal) && engine.CropGeometry.Contains("+0+") &&
            engine.State==PlaybackState.Paused,"detect and remove letterboxing on generated video without resuming");
        foreach(var (name,width,height) in new[]{("sample4k.mp4",3840,2160),("sample8k.mp4",7680,4320)})
        {
            home.Import([Path.Combine(path,name)],true);
            WaitFor(()=>engine.HasVideo && engine.State==PlaybackState.Playing && engine.FrameSize==(width,height) &&
                engine.Time>0 && home.SuppressExtraDecode,30000);
            Check(engine.CropGeometry.Length==0 && home.SuppressExtraDecode,$"{name} renders {width} × {height} with one decoder and no inherited crop");
        }
    }
}
