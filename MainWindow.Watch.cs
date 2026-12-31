using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct ViewPoint { internal float Yaw, Pitch, Roll, Fov; }
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
    internal static extern int libvlc_video_update_viewpoint(nint player, ref ViewPoint point,
        [MarshalAs(UnmanagedType.I1)] bool absolute);
}
public sealed partial class PlaybackEngine
{
    internal bool Pan(float yaw,float pitch,bool reset=false)
    {
        var point=new Native.ViewPoint { Yaw=yaw, Pitch=pitch, Fov=reset ? 80 : 0 };
        return Native.libvlc_video_update_viewpoint(Player,ref point,reset)==0;
    }
}

public partial class MainWindow
{
    private bool _skipIntro,_panning;
    private Point? _panFrom;
    private static string CrashFile => Path.Combine(PlayerData.Root,"recovery.json");

    private void UserSeek(long ms)
    {
        if(_engine?.Seekable!=true) return;
        var time=Math.Clamp(ms,0,_engine.Length);
        _engine.Seek(time);
        ShowSeekOsd(time);
    }

    private void TogglePan()
    {
        _panFrom=null;
        _panning=!_panning && _engine?.Pan(0,0,true)==true;
        Notice(_panning ? "Drag to look around in tagged 360° videos." : "360° pan off.");
    }
    private void PanVideo(MouseEventArgs e)
    {
        if(!_panning || e.LeftButton!=MouseButtonState.Pressed || !Stage.IsMouseOver)
        { _panFrom=null; return; }
        var point=e.GetPosition(Stage);
        if(_panFrom is Point start)
            _engine?.Pan((float)((start.X-point.X)*.22),(float)((point.Y-start.Y)*.22));
        _panFrom=point;
    }

    private void BossKey()
    {
        if(_active && _engine!=null) _engine.Pause(true);
        _mini?.Close();
        _musicView?.Close();
        ExitPictureInPicture();
        if(_fullscreen) ToggleFull();
        WindowState=WindowState.Minimized;
    }

    private EpisodeRule? Rule(MediaItem item) => !_prefs.PrivateMode && !item.IsAudio && item.IsLocal
        ? _prefs.Rules.GetValueOrDefault(Path.GetDirectoryName(item.Source)??"") : null;
    private bool SkipCredits(MediaItem item, PlaybackState state) =>
        state==PlaybackState.Playing && _loaded && _loop.B==null && _engine is { Seekable:true } &&
        Rule(item) is { Outro:>0 } rule && rule.Fits(_engine.Length) && _engine.Time>=_engine.Length-rule.Outro*1000L;
    private void SkipOpening(MediaItem item)
    {
        if(!_skipIntro || !_loaded || _engine is not { Seekable:true }) return;
        _skipIntro=false;
        if(Rule(item) is { Intro:>0 } rule && rule.Fits(_engine.Length) && _engine.Time<rule.Intro*1000L)
            UserSeek(rule.Intro*1000L);
    }

    private TextBlock Hint(Panel target,string text)
    {
        var block=new TextBlock {Text=text,Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,8)};
        target.Children.Add(block);
        return block;
    }
    private TextBox Field(Panel target,string label,string value)
    {
        Hint(target,label);
        var box=new TextBox {Text=value,Padding=new Thickness(8),Foreground=(Brush)FindResource("Ink"),
            Background=(Brush)FindResource("Line"),BorderThickness=new Thickness(0),CaretBrush=Accent,MaxLength=256};
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        target.Children.Add(box);
        return box;
    }
    private void EpisodeSettings()
    {
        if(Current is not {IsLocal:true} item || Path.GetDirectoryName(item.Source) is not string folder) return;
        var panel=new StackPanel { Margin=new Thickness(22) };
        var win=Dialog("Skip intro & outro",panel);
        Hint(panel,"Applies to videos in "+folder+". Use zero to disable either skip.");
        var rule=Rule(item)??new EpisodeRule(0,0);
        var a=Field(panel,"Skip first (seconds)",rule.Intro.ToString());
        var b=Field(panel,"Skip last (seconds)",rule.Outro.ToString());
        var hint=Hint(panel,"Leave at least five seconds of playback. Shorter files are ignored.");
        panel.Children.Add(MusicButton("Save for this folder",()=>{
            if(!int.TryParse(a.Text,out int intro)||!int.TryParse(b.Text,out int outro)||
                intro is <0 or >3600 || outro is <0 or >3600)
            { hint.Text="Enter whole seconds from 0 through 3600.";return; }
            if(intro+outro==0) _prefs.Rules.Remove(folder);
            else _prefs.Rules[folder]=new(intro,outro);
            _skipIntro=true; SaveSession(); win.Close();
        },true));
        win.ShowDialog();
    }

    private bool CanRecover => !_testing && !App.IsVerification && !_prefs.PrivateMode && _prefs.KeepHistory && _prefs.CrashRecovery;
    private void Checkpoint()
    {
        if(!CanRecover || !_loaded || Current is not { IsLocal:true } item || !PlayerData.Local(item.Source))
        { EndSession(); return; }
        try { InterruptedTrack.Write(CrashFile,JsonSerializer.SerializeToUtf8Bytes(new InterruptedTrack(item.Source,_engine?.Time??0))); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
    }
    private void EndSession()
    {
        if(_testing || App.IsVerification) return;
        try { File.Delete(CrashFile); } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
    }
    private void RecoverSession()
    {
        if(!CanRecover || InterruptedTrack.Consume(CrashFile) is not {} last || !File.Exists(last.Path)) return;
        var item=_items.FirstOrDefault(m=>m.Source==last.Path);
        if(item==null) Import([last.Path],true); else Start(_items.IndexOf(item));
        if(Current?.Source!=last.Path) return;
        _resume=last.Position;
        Notice("Restored the last interrupted playback.");
    }

    private static BitmapSource LoadPhoto(string path,int width)
    {
        using var file=File.OpenRead(path);
        var img=new BitmapImage();
        img.BeginInit();
        img.CacheOption=BitmapCacheOption.OnLoad;
        img.DecodePixelWidth=width;
        img.StreamSource=file;
        img.EndInit(); img.Freeze();
        return img;
    }

    private void ShowGallery(bool shots)
    {
        if(_prefs.PrivateMode) return;
        SavePosition();
        var root=new DockPanel{Margin=new Thickness(16)};
        var win=new Window{Owner=this,Style=(Style)FindResource("BaseWindow"),Width=754,Height=535,Content=root,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Title=shots?"Screenshot gallery":"Continue watching"};
        var info=Hint(root,shots?"Select a snapshot to view the full image.":"Select a video to resume from its saved position.");
        DockPanel.SetDock(info,Dock.Top);
        var cards=new WrapPanel();
        root.Children.Add(new ScrollViewer { Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        using var request=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        win.Closed+=(_,_)=>request.Cancel();
        var token=request.Token;
        var requests=new List<(Image View,string Path,long At)>();
        try
        {
            foreach(string path in shots ? _prefs.Screenshots : _prefs.Recent)
            {
                if(!shots && MediaFiles.IsAudioFile(path)) continue;
                long at=shots?0:_history?.Position(path)??0;
                if(!shots && at<=0) continue;
                var image=new Image { Width=200,Height=112,Stretch=Stretch.UniformToFill };
                var tile=new StackPanel {Width=200};
                tile.Children.Add(image);
                tile.Children.Add(new TextBlock { Text=Path.GetFileName(path),Margin=new Thickness(0,6,0,2),
                    TextTrimming=TextTrimming.CharacterEllipsis,Foreground=(Brush)FindResource("Ink") });
                tile.Children.Add(new TextBlock { Text=shots?"View snapshot":"Resume at "+Clock(at),Foreground=Accent });
                var button=new Button {Content=tile,ToolTip=path,Style=(Style)FindResource("Secondary"),
                    Height=184,Margin=new Thickness(4),Padding=new Thickness(8)};
                button.Click+=(_,_)=>{
                    if(!File.Exists(path)) {info.Text="The file is no longer available.";return;}
                    if(shots)
                    {
                        try
                        {
                            new Window { Owner=win,Title=Path.GetFileName(path),Width=790,Height=500,Background=Brushes.Black,
                                WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=new Image{ Source=LoadPhoto(path,1920) } }.ShowDialog();
                        }
                        catch(Exception){info.Text="Cannot read this snapshot.";}
                    }
                    else
                    {
                        win.Close();
                        var old=_items.FirstOrDefault(m=>m.Source==path);
                        if(old!=null) Start(_items.IndexOf(old)); else Import([path],true);
                    }
                };
                cards.Children.Add(button);
                requests.Add((image,path,at));
            }
        }
        catch(Exception){info.Text="Resume history is unavailable.";}
        if(cards.Children.Count==0) info.Text=shots?"Use Ctrl+S during playback to save your first screenshot.":"No unfinished videos yet. Enable history in Preferences and watch part of a video.";
        win.Loaded+=async (_,_)=>{
            foreach(var entry in requests)
            {
                if(token.IsCancellationRequested) break;
                try
                {
                    if(shots) entry.View.Source=await Task.Run(()=>LoadPhoto(entry.Path,216),token);
                    else if(!_prefs.LowMemory)
                        entry.View.Source=await _previewDecoder.RenderAsync(new MediaItem(entry.Path,""),entry.At,token);
                }
                catch(Exception){ /* A missing thumbnail does not block other cards. */ }
            }
        };
        win.ShowDialog();
    }
}
