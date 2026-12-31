using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private CancellationTokenSource? _barScan;
    private long _nextSizeCheck;
    private (int Width,int Height) _sourceSize;
    private string? _geometryApplied;
    private PictureTrim _pictureTrim;
    private string _frameMode="Original";
    private bool _reserveDecoder;
    internal bool SuppressExtraDecode => _reserveDecoder && _engine?.State != PlaybackState.Paused;

    internal static int UhdTier(int w,int h) =>
        Math.Max(w,h)>=7680 || (long)w*h>=7680L*4320 ? 8 :
        Math.Max(w,h)>=3840 || (long)w*h>=3840L*2160 ? 4 : 0;

    private void UpdateUhdPriority()
    {
        bool reserve = _prefs.UhdPriority && UhdTier(_sourceSize.Width,_sourceSize.Height)>0;
        if (reserve!=_reserveDecoder || (reserve && (_thumbnailRequest!=null || _frames.Count!=0) && SuppressExtraDecode))
        {
            HideThumbnail();
            _frames.Clear();
        }
        _reserveDecoder = reserve;
    }

    private void CancelBarScan() { _barScan?.Cancel(); _barScan=null; }

    private void ResetFraming()
    {
        CancelBarScan();
        if (!string.IsNullOrEmpty(_geometryApplied)) _engine?.Crop(null);
        _geometryApplied=null;
        _frameMode="Original";
        _pictureTrim=default;
        _sourceSize=default;
        _reserveDecoder=false;
        _nextSizeCheck=0;
    }

    private void UpdateVideoFraming()
    {
        if (_engine==null || _music!=false) return;
        long now=Environment.TickCount64;
        if(now<_nextSizeCheck && _frameMode!="Fill player" && _geometryApplied!=null && !_reserveDecoder) return;
        if (!_engine.HasVideo) return;
        if (now>=_nextSizeCheck)
        {
            _nextSizeCheck=now+1500;
            var size=_engine.FrameSize;
            if (size.Width>0 && size.Height>0) _sourceSize=size;
            UpdateUhdPriority();
        }
        if (_frameMode=="Fill player" || _geometryApplied==null) ApplyGeometry();
    }

    private void ApplyGeometry()
    {
        if (_engine==null || _sourceSize.Width<=0) return;
        string geometry = _frameMode switch {
            "Fill player" when Surface.ActualWidth>0 && Surface.ActualHeight>0 =>
                $"{Math.Max(1,(int)Math.Round(Surface.ActualWidth))}:{Math.Max(1,(int)Math.Round(Surface.ActualHeight))}",
            "4:3" or "16:9" or "1:1" => _frameMode,
            "2.39:1" => "239:100",
            "Manual" => _pictureTrim.Geometry(_sourceSize.Width,_sourceSize.Height) ?? "",
            _ => ""
        };
        if (_geometryApplied==geometry) return;
        if (geometry.Length>0 || _geometryApplied!=null) _engine.Crop(geometry.Length>0 ? geometry : null);
        _geometryApplied=geometry;
    }

    internal void SetFraming(string mode, PictureTrim trim=default)
    {
        if (!PlayingVideo || _engine==null || !trim.Valid) return;
        CancelBarScan();
        _sourceSize=_engine.FrameSize;
        _frameMode=mode;
        _pictureTrim=trim;
        _zoom=0;
        _engine.Zoom(0);
        _engine.Aspect(null);
        ApplyGeometry();
    }

    internal async Task DetectBarsAsync()
    {
        if (_engine is not { Seekable:true } player || Current is not { } item || !VideoPreview.Supports(item) || _rotation!=0)
        { Notice("Automatic detection needs an unrotated local video. Use manual crop for other sources."); return; }
        CancelBarScan();
        HideThumbnail();
        using var job=_barScan=new CancellationTokenSource();
        var frames=new List<PictureTrim>();
        long length=player.Length;
        var points=new[]{player.Time, length/3, 2*length/3};
        Notice("Checking video edges…",10000);
        try
        {
            foreach (long ms in points.Distinct())
            {
                var frame=await _previewDecoder.RenderAsync(item,Math.Clamp(ms,0,Math.Max(0,length-200)),job.Token);
                job.Token.ThrowIfCancellationRequested();
                if (frame!=null && PictureTrim.Measure(frame) is { } trim) frames.Add(trim);
            }
            if (Current!=item || player!=_engine || _barScan!=job) return;
            var result=PictureTrim.Consensus(frames);
            if(result==default) { Notice("No consistent black bars found. Try Fill player or Manual."); return; }
            SetFraming("Manual",result);
            Notice("Black bars cropped. Choose Original to restore the full frame.");
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        { if(!job.IsCancellationRequested) Notice("Could not sample this video. Use manual crop."); }
        finally { if (_barScan==job) _barScan=null; }
    }

    internal Window FramingDialog()
    {
        var panel=new StackPanel { Margin=new Thickness(22,16,22,20) };
        var dialog=Dialog("Crop & remove black bars",panel);
        dialog.MaxHeight=SystemParameters.WorkArea.Height-36;
        dialog.Content=new ScrollViewer { Content=panel,Background=dialog.Background,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text="Video framing",FontSize=21,FontWeight=FontWeights.SemiBold });
        Hint(panel,"Fill player crops the edges to match the window. Detect bars checks the picture inside a local video. The original file stays unchanged.");
        var modes=new ComboBox { ItemsSource=new[]{"Original","Fill player","16:9","2.39:1","4:3","1:1","Manual"},
            SelectedItem=_frameMode, Padding=new Thickness(8), Foreground=System.Windows.Media.Brushes.Black };
        panel.Children.Add(modes);
        Hint(panel,"Manual crop   ·   Percentage removed from each edge");
        Slider Edge(string side,double value)
        {
            var row=new DockPanel { Margin=new Thickness(0,4,0,6) };
            row.Children.Add(new TextBlock { Text=side,Width=66,VerticalAlignment=VerticalAlignment.Center });
            var number=new TextBlock { Width=55,TextAlignment=TextAlignment.Right,Foreground=Accent,VerticalAlignment=VerticalAlignment.Center };
            DockPanel.SetDock(number,Dock.Right);
            row.Children.Add(number);
            var slider=new Slider { Minimum=0,Maximum=40,Value=value*100,IsSnapToTickEnabled=true,TickFrequency=.5,IsMoveToPointEnabled=true };
            System.Windows.Automation.AutomationProperties.SetName(slider,side);
            void Update() => number.Text=$"{slider.Value:0.#}%";
            Update();
            slider.ValueChanged+=(_,_)=>{ Update(); modes.SelectedItem="Manual"; };
            row.Children.Add(slider);
            panel.Children.Add(row);
            return slider;
        }
        var l=Edge("Left",_pictureTrim.Left); var t=Edge("Top",_pictureTrim.Top);
        var r=Edge("Right",_pictureTrim.Right); var b=Edge("Bottom",_pictureTrim.Bottom);
        Hint(panel,"Applying a crop resets zoom and aspect ratio. Use Ctrl + wheel to zoom again.");
        var bar=new WrapPanel { Margin=new Thickness(0,8,0,0) };
        bar.Children.Add(MusicButton("Apply",()=>{
            SetFraming(modes.SelectedItem?.ToString() ?? "Original",new(l.Value/100,t.Value/100,r.Value/100,b.Value/100));
            dialog.Close();
        },true));
        var auto=MusicButton("Detect bars",()=>{ dialog.Close(); _=DetectBarsAsync(); });
        auto.IsEnabled=_rotation==0 && _engine?.Seekable==true && Current is { } item && VideoPreview.Supports(item);
        bar.Children.Add(auto);
        bar.Children.Add(MusicButton("Original",()=>{ SetFraming("Original");dialog.Close(); }));
        bar.Children.Add(MusicButton("Cancel",dialog.Close));
        panel.Children.Add(bar);
        return dialog;
    }

    private void ShowFraming() => FramingDialog().ShowDialog();
}
