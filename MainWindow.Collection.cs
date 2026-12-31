using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    internal string PlaybackFilters()
    {
        var effects=new List<string>();
        if(_prefs.ListeningMode is "spatializer" or "stereowiden" or "karaoke") effects.Add(_prefs.ListeningMode);
        if(_prefs.Normalize) effects.Add("normvol");
        return string.Join(':',effects);
    }

    private void AddLiveEffects(ContextMenu menu)
    {
        var effects=new MenuItem { Header=T("Live sound effects") };
        void Set(string effect,bool normalize)
        {
            _prefs.ListeningMode=effect; _prefs.Normalize=normalize;
            DropIncoming();
            StopPulse();
            if(_active) ReloadPlayback(_rotation); else ReplaceVideoEngine(0);
            SaveSession();
            Notice("Sound effects updated. Live streams restart at the live edge.");
        }
        foreach(var (name,id) in new[]{("Original",""),("3D surround","spatializer"),("Stereo virtualizer","stereowiden"),("Karaoke","karaoke")})
        {
            var option=new MenuItem{Header=name,IsChecked=_prefs.ListeningMode==id};
            option.Click+=(_,_)=>Set(id,_prefs.Normalize);
            effects.Items.Add(option);
        }
        effects.Items.Add(new Separator());
        var automatic=new MenuItem{Header=T("Automatic volume normalization"),IsChecked=_prefs.Normalize};
        automatic.Click+=(_,_)=>Set(_prefs.ListeningMode,!_prefs.Normalize);
        effects.Items.Add(automatic);
        var pro=new MenuItem { Header="Adjustable surround, 8D & karaoke…" };
        pro.Click+=(_,_)=>ShowSound();
        effects.Items.Add(pro);
        menu.Items.Add(effects);
    }

    private void AddCollectionTools(ContextMenu menu)
    {
        if(!_prefs.PrivateMode && _prefs.KeepHistory)
        {
            if(Current is {IsAudio:true,IsLocal:true} song)
            {
                var info=_prefs.Plays.GetValueOrDefault(song.Source)??new Listening(0,DateTime.UtcNow,false);
                Add(menu,"Favorite this song",()=>{
                    var entry=_prefs.Plays.GetValueOrDefault(song.Source)??info;
                    _prefs.Plays[song.Source]=entry with {Starred=!entry.Starred}; SaveSession();
                },info.Starred);
            }
            Add(menu,"Smart mix · favorites & frequent",()=>PlayMix(false));
            Add(menu,"Smart mix · less played",()=>PlayMix(true));
        }
        Add(menu,"Edit MP3 tags…",EditTags);
        Add(menu,"Find album art…",FindCover);
        Add(menu,"Find duplicate songs…",FindDuplicates);
    }
    private async void PlayMix(bool discovery)
    {
        string[] files=Listening.Mix(_prefs.Plays,discovery);
        string[] available=await Task.Run(()=>files.Where(File.Exists).Take(40).ToArray());
        if(_lifetime.IsCancellationRequested || _prefs.PrivateMode) return;
        if(available.Length==0) { Notice("Play local music with history enabled to build a mix.");return; }
        Import(available,true);
    }

    private ListBox CollectionList(Panel target,double height)
    {
        var list=new ListBox {Height=height,Background=(Brush)FindResource("Panel"),Foreground=(Brush)FindResource("Ink"),
            Margin=new Thickness(0,8,0,14),BorderThickness=new Thickness(0),Padding=new Thickness(4)};
        target.Children.Add(list);
        return list;
    }

    private async void EditTags()
    {
        if(_engine==null) return;
        var choose=new OpenFileDialog {Title="Choose an MP3",Filter="MP3 audio|*.mp3",
            FileName=Current is { IsLocal:true } m && Path.GetExtension(m.Source).Equals(".mp3",StringComparison.OrdinalIgnoreCase)?m.Source:""};
        if(choose.ShowDialog(this)!=true) return;
        string file=choose.FileName;
        try
        {
            using var tags=_engine.OpenMusicTags();
            var song=await Task.Run(()=>tags.Read(file,_lifetime.Token));
            if(_lifetime.IsCancellationRequested) return;
            var panel=new StackPanel {Margin=new Thickness(22)};
            var win=Dialog("Edit MP3 tags",panel);
            Hint(panel,Path.GetFileName(file)+"  ·  Save a new copy with updated tags.");
            var title=Field(panel,"Title",song.Title);
            var artist=Field(panel,"Artist",song.Artist);
            var album=Field(panel,"Album",song.Album);
            var genre=Field(panel,"Genre",song.Genre);
            var tip=Hint(panel,"The original recording and artwork are preserved.");
            var save=MusicButton("Save a copy…",null,true);
            panel.Children.Add(save);
            save.Click+=async (_,_)=>{
                var pick=new SaveFileDialog{Filter="MP3 audio|*.mp3",FileName=Path.GetFileNameWithoutExtension(file)+" - tagged.mp3"};
                if(pick.ShowDialog(win)!=true) return;
                var (a,b,c,d)=(title.Text,artist.Text,album.Text,genre.Text);
                string output=pick.FileName;
                save.IsEnabled=false;
                try
                {
                    await Task.Run(()=>Mp3Tags.Copy(file,output,a,b,c,d));
                    if(win.IsVisible) win.Close();
                    Notice("Tagged MP3 saved.");
                }
                catch(Exception e){tip.Text="Choose a new file. "+e.Message;}
                finally{save.IsEnabled=true;}
            };
            win.ShowDialog();
        }
        catch(Exception ex){if(!_lifetime.IsCancellationRequested) Notice("Could not read this MP3. "+ex.Message);}
    }

    private void FindCover()
    {
        var panel=new StackPanel{Margin=new Thickness(20)};
        var win=Dialog("Album artwork",panel);
        var term=Field(panel,"Artist or album",Current is {IsAudio:true,IsLocal:true} song && !_prefs.PrivateMode?song.Title:"");
        var status=Hint(panel,"Search sends only the text above to Apple. Select an album to preview its artwork.");
        var list=CollectionList(panel,110);
        list.DisplayMemberPath=nameof(Cover.Caption);
        var art=new Image{Width=170,Height=170,Margin=new Thickness(0,0,0,14)};
        panel.Children.Add(art);
        var bar=new StackPanel{Orientation=Orientation.Horizontal};
        var search=MusicButton("Search albums",null,true);
        var save=MusicButton("Save JPEG…",null);
        save.IsEnabled=false;
        bar.Children.Add(search);bar.Children.Add(save);panel.Children.Add(bar);
        using var scope=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        win.Closed+=(_,_)=>scope.Cancel();
        byte[]? jpeg=null;
        search.Click+=async (_,_)=>{
            if(string.IsNullOrWhiteSpace(term.Text)) return;
            search.IsEnabled=false;list.ItemsSource=null;status.Text="Searching…";
            try
            {
                var rows=await Cover.Search(term.Text.Trim(),scope.Token);
                if(!win.IsVisible) return;
                list.ItemsSource=rows;
                status.Text=rows.Length>0?"Select a result to preview.":"No matching artwork.";
            }
            catch(Exception){status.Text="Album search is unavailable. Try again later.";}
            finally{search.IsEnabled=true;}
        };
        list.SelectionChanged+=async (_,_)=>{
            save.IsEnabled=false;art.Source=null;jpeg=null;
            if(list.SelectedItem is not Cover row) return;
            try
            {
                var bytes=await row.Download(scope.Token);
                if(!ReferenceEquals(list.SelectedItem,row)) return;
                using var mem=new MemoryStream(bytes);
                var image=new BitmapImage();
                image.BeginInit();image.StreamSource=mem;image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=170;image.EndInit();
                art.Source=image;jpeg=bytes;save.IsEnabled=true;
                status.Text="Save as cover.jpg in your album folder.";
            }
            catch(Exception){status.Text="Could not preview that album cover.";}
        };
        save.Click+=(_,_)=>{
            var dest=new SaveFileDialog{FileName="cover.jpg",Filter="Album art|*.jpg"};
            if(jpeg==null || dest.ShowDialog(win)!=true || jpeg==null) return;
            try {InterruptedTrack.Write(dest.FileName,jpeg,false);win.Close();Notice("Album art saved.");}
            catch(Exception){status.Text="Choose a writable folder and an unused filename.";}
        };
        win.ShowDialog();
    }

    private void FindDuplicates()
    {
        var select=new OpenFolderDialog { Title="Compare songs in this folder and its subfolders" };
        if(select.ShowDialog(this)!=true) return;
        var folder=select.FolderName;
        var panel=new StackPanel{Margin=new Thickness(22)};
        var win=Dialog("Duplicate music finder",panel);win.Width=Math.Min(780,SystemParameters.WorkArea.Width);
        var status=Hint(panel,"Comparing file sizes and SHA-256 hashes… Close to cancel.");
        var list=CollectionList(panel,305);
        using var scope=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token=scope.Token;
        win.Closed+=(_,_)=>scope.Cancel();
        win.Loaded+=async (_,_)=>{
            try
            {
                var groups=await Task.Run(()=>Listening.FindDuplicates(folder,token),token);
                if(token.IsCancellationRequested) return;
                status.Text=$"{groups.Count} exact duplicate groups. Double-click a file to play. Nothing is deleted.";
                list.ItemsSource=groups.SelectMany((g,n)=>g.Select(s=>$"{n+1:000}   {s}")).ToArray();
            }
            catch(OperationCanceledException){}
            catch(Exception ex){status.Text="Scan interrupted. "+ex.Message;}
        };
        list.MouseDoubleClick+=(_,_)=>{
            if(list.SelectedItem is string row)
            { win.Close();Import([row[(row.IndexOf("   ",StringComparison.Ordinal)+3)..]],true); }
        };
        win.ShowDialog();
    }
}
