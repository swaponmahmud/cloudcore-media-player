using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private CancellationTokenSource? _coverRequest;
    private BitmapSource? _nowCover;
    private Brush? _badgeBackground;
    private string _coverStatus = "";

    private void AddCoverTools(ContextMenu menu) =>
        Add(menu,"Automatic album covers…",CoverOptions,_prefs.OnlineCovers);

    private void CoverOptions()
    {
        var panel=new StackPanel { Margin=new Thickness(24) };
        var win=Dialog("Album covers",panel);
        var auto=new CheckBox { Content="Look up missing album covers automatically",
            Foreground=win.Foreground,IsChecked=_prefs.OnlineCovers };
        panel.Children.Add(auto);
        Hint(panel,"Local cover images and embedded art take priority. For missing artwork, CC Player sends the artist and song title to MusicBrainz, then requests matching cover images from the Cover Art Archive.");
        Hint(panel,"Untagged tracks can use an Artist - Title filename. Images are cached in the player profile. Your audio files stay on this PC. Private mode disables online requests and the cache.");
        var image=new Image { Width=150,Height=150,Stretch=Stretch.Uniform,Source=_nowCover,
            Visibility=_nowCover!=null?Visibility.Visible:Visibility.Collapsed };
        panel.Children.Add(image);
        Hint(panel,_prefs.PrivateMode?"Private mode is active.":_coverStatus);
        var buttons=new WrapPanel { Margin=new Thickness(0,6,0,0) };
        buttons.Children.Add(MusicButton("Save",()=>{
            _prefs.OnlineCovers=auto.IsChecked==true;
            SaveSession();
            win.Close();
            RequestCover();
        },true));
        var once=MusicButton("Find or retry now",()=> { win.Close(); RequestCover(true); });
        once.IsEnabled=!_prefs.PrivateMode && Current is { IsAudio:true,IsLocal:true };
        buttons.Children.Add(once);
        buttons.Children.Add(MusicButton("Cancel",win.Close));
        panel.Children.Add(buttons);
        win.ShowDialog();
    }

    private void ApplyCover(BitmapSource? image)
    {
        if (ReferenceEquals(image,_nowCover)) return;
        _nowCover=image;
        if (AudioBadge.Parent is Border badge)
        {
            _badgeBackground??=badge.Background;
            badge.Background=image==null?_badgeBackground:new ImageBrush(image){Stretch=Stretch.UniformToFill};
            badge.Width=badge.Height=image!=null && Stage.ActualHeight>360?128:72;
            AudioBadge.Visibility=image==null?Visibility.Visible:Visibility.Hidden;
        }
        UpdateDeck();
    }

    private void CancelCover()
    {
        _coverRequest?.Cancel();
        _coverRequest=null;
        _coverStatus="";
        ApplyCover(null);
    }

    private async void RequestCover(bool oneTime=false)
    {
        CancelCover();
        if(!_active || _engine==null || Current is not {IsLocal:true,IsAudio:true} item) return;
        using var request=_coverRequest=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token=request.Token;
        bool Live() => !token.IsCancellationRequested && ReferenceEquals(Current,item) && _active;
        void Status(string message)
        {
            if(!Live()) return;
            _coverStatus=message;
            if(oneTime) Notice(message);
        }
        try
        {
            _coverStatus="Checking local artwork…";
            var local=await Task.Run(()=>CoverArtLocal.Find(item.Source,token),token);
            if(!Live()) return;
            if(local!=null) { ApplyCover(local); Status("Using local artwork."); return; }
            _coverStatus="No matching local cover. You can look up this song once or enable automatic searches.";
            if(_prefs.PrivateMode || _testing || App.IsVerification) return;
            var cache=CoverArtService.Cache(item.Source);
            var saved=await Task.Run(()=>CoverArtLocal.Read(cache),token);
            if(!Live()) return;
            if(saved!=null) { ApplyCover(saved); Status("Using a saved cover."); return; }
            if(!CoverArtService.Permitted(_prefs.OnlineCovers,oneTime,_prefs.PrivateMode,_testing)) return;
            _coverStatus="Looking for a matching album…";
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(18));
            using var reader=_engine.OpenMusicTags();
            var song=await Task.Run(()=>reader.Read(item.Source,deadline.Token),deadline.Token);
            if(!Live() || _prefs.PrivateMode) return;
            var found=await Task.Run(()=>CoverArtService.Shared.Download(song,cache,deadline.Token),deadline.Token);
            if(!Live() || _prefs.PrivateMode) return;
            if(found==null) { Status("No exact artwork match. Check the artist and title or use Find album art."); return; }
            ApplyCover(found);
            Status("Album cover saved in the player profile.");
        }
        catch(OperationCanceledException) when (token.IsCancellationRequested) { }
        catch(OperationCanceledException) { Status("Cover lookup timed out. Choose Find or retry now."); }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException
            or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or FormatException
            or KeyNotFoundException or ArgumentException or NotSupportedException)
        {
            Status("Album cover unavailable. Choose Find or retry now.");
        }
        finally { if(_coverRequest==request) _coverRequest=null; }
    }
}
