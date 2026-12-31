using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LookPopup=System.Windows.Controls.Primitives.Popup;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private MusicSpectrum? _lookSpectrum;
    private MediaItem? _lookSong;
    private readonly DispatcherTimer _pulseTimer=new() { Interval=TimeSpan.FromMilliseconds(41) };
    private LookPopup? _hud;
    private TextBlock? _hudText,_hudGlyph;
    private Border? _hudLevel;
    private long _hudExpires;

    private void LookTick()
    {
        if(_hud?.IsOpen==true && (Environment.TickCount64>=_hudExpires || !IsVisible || WindowState==WindowState.Minimized))
            HideHud();
        MediaItem? wanted=!_prefs.LowMemory && _look.Visualizer && _musicView==null && IsModern && _active && _engine!=null &&
            AudioCard.IsVisible && WindowState!=WindowState.Minimized && Current is { IsLocal:true,IsAudio:true }
            ? Current : null;
        if(_lookSong!=wanted)
        {
            StopPulse();
            _lookSong=wanted;
            if(wanted!=null && _engine!=null)
            {
                try { _lookSpectrum=new MusicSpectrum(_engine,wanted,Surface.Handle); }
                catch(InvalidOperationException) { return; }
                Pulse.Visibility=Visibility.Visible;
                _pulseTimer.Tick+=DrawPulse;
                _pulseTimer.Start();
            }
        }
        if(_engine!=null) _lookSpectrum?.Sync(_engine,_speed);
    }

    private void DrawPulse(object? sender,EventArgs e)
    {
        if(_lookSpectrum!=null && _engine!=null && Pulse.IsVisible)
            Pulse.Draw(_lookSpectrum.Levels(_engine.State==PlaybackState.Playing),PlayFace.Background);
    }

    private void StopPulse()
    {
        _pulseTimer.Stop();
        _pulseTimer.Tick-=DrawPulse;
        _lookSpectrum?.Dispose();
        _lookSpectrum=null;
        _lookSong=null;
        Pulse.Visibility=Visibility.Collapsed;
    }

    private void LookClosing()
    {
        HideHud();
        StopPulse();
    }

    private void HideHud()
    {
        if (_hud!=null) _hud.IsOpen=false;
    }

    private void ShowVolumeOsd() => ShowHud(_mute||Volume.Value==0?"\uE74F":"\uE767",
        _mute?"Muted":$"{Volume.Value:0}%",_mute?0:Volume.Value/Math.Max(1,Volume.Maximum));
    private void ShowSeekOsd(long ms)
    {
        long length=_engine?.Length??0;
        if (length>0)
            ShowHud("\uE768",Clock(ms)+"  /  "+Clock(length),ms/(double)length);
    }

    private void ShowHud(string glyph,string label,double progress)
    {
        if(!IsLoaded || !IsVisible || (!IsActive && !OwnedWindows.OfType<Window>().Any(w=>w.IsActive)) || WindowState==WindowState.Minimized ||
            Stage.ActualWidth<256 || Stage.ActualHeight<85 || IsPhone) return;
        if(_hud==null)
        {
            _hudText=new TextBlock { Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,FontSize=15,
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center };
            _hudGlyph=new TextBlock { FontFamily=new("Segoe MDL2 Assets"),FontSize=17,Foreground=Accent,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center };
            var row=new Grid();
            row.Children.Add(_hudText);
            row.Children.Add(_hudGlyph);
            var fill=new LinearGradientBrush(Color.FromRgb(92,169,255),Color.FromRgb(100,250,212),0);
            _hudLevel=new Border { Background=fill,CornerRadius=new CornerRadius(3),HorizontalAlignment=HorizontalAlignment.Left };
            var content=new StackPanel();
            content.Children.Add(row);
            content.Children.Add(new Border { Child=_hudLevel,Height=5,Width=210,Background=PlayerSkin.Paint("#40598599"),
                CornerRadius=new CornerRadius(3),Margin=new Thickness(0,10,0,0) });
            var card=new Border { Background=PlayerSkin.Paint("#EB09192B"),BorderBrush=PlayerSkin.Paint("#6D91EBE6"),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Child=content,Padding=new Thickness(16,11,16,13) };
            _hud=new LookPopup { Placement=PlacementMode.RelativePoint,PlacementTarget=Stage,StaysOpen=true,
                IsHitTestVisible=false,AllowsTransparency=true,Focusable=false,Child=card };
        }
        _hudText!.Text=label;
        _hudGlyph!.Text=glyph;
        double target = 210*Math.Clamp(progress,0,1);
        double start = _hud.IsOpen ? _hudLevel!.ActualWidth : 0;
        _hudLevel!.BeginAnimation(WidthProperty,new DoubleAnimation(start,target,TimeSpan.FromMilliseconds(150))
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        _hud.HorizontalOffset=(Stage.ActualWidth-244)/2;
        _hud.VerticalOffset=Math.Clamp(Stage.ActualHeight*.09,9,60);
        _hudExpires=Environment.TickCount64+1100;
        if (!_hud.IsOpen)
        {
            var motion = new TranslateTransform();
            _hud.Child.RenderTransform = motion;
            motion.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-7,0,TimeSpan.FromMilliseconds(140)));
        }
        _hud.IsOpen=true;
        _hud.Child.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(190))
            { BeginTime=TimeSpan.FromMilliseconds(900) });
    }
}
