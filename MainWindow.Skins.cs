using System.IO;
using System.Windows.Shell;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private SkinPreferences _preferences = new();
    private PlayerSkin? _skin;
    private bool? _music;
    internal string SkinId => _skin?.Id ?? "modern";

    private readonly string? _profilePath;
    private long _nextSkinCheck;
    private bool _editingSkins;
    private DateTime _skinStamp;
    private void LoadSkins()
    {
        if (_profilePath != null) _preferences = SkinPreferences.Load(_profilePath);
        SizeChanged += (_, _) => ResizeSkin();
        Activated += (_, _) => ReloadSkins(true);
        RefreshSkin();
    }

    private void ReloadSkins(bool force = false)
    {
        if (_editingSkins || _profilePath == null) return;
        try
        {
            var stamp = File.GetLastWriteTimeUtc(_profilePath);
            if (!force && stamp == _skinStamp) return;
            if (SkinPreferences.TryLoad(_profilePath, out var saved))
            {
                _skinStamp = stamp;
                if (_preferences != saved) PreviewSkins(saved);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
    }

    private void ShowSettings(object sender, RoutedEventArgs e) => PreferencesDialog(false);
    private void PreferencesDialog(bool defaults)
    {
        if (_editingSkins) return;
        ReloadSkins(true);
        var before = _preferences;
        _editingSkins = true;
        try
        {
            var picker = new SettingsWindow(before, PreviewSkins, defaults, _profilePath, _music) { Owner = this };
            if (_testing)
            {
                picker.WindowStartupLocation = WindowStartupLocation.Manual;
                picker.Left = picker.Top = -5000;
                picker.ShowActivated = false;
            }
            bool saved = picker.ShowDialog() == true;
            PreviewSkins(saved ? picker.Selection : before);
            if (saved && _profilePath != null)
                Notice(_music == null ? $"Saved    {_preferences.Resolve(null).Name}" : "Skin settings saved", 2400);
        }
        finally { _editingSkins = false; ReloadSkins(true); }
    }

    internal void PreviewSkins(SkinPreferences choices)
    {
        _preferences = choices;
        RefreshSkin();
    }


    private MovieControls? _movie;
    private readonly Dictionary<string,Canvas> _players = [];
    private string[]? _deckItems;
    private (string Rate, string Bitrate) _info = ("-- kHz", "-- Kbps");
    private float _preamp;
    private bool _eqEnabled = true;
    private readonly Dictionary<string, Size> _sizes = [];
    private bool IsModern => SkinId is "modern" or "custom" or "gold";
    private bool IsPhone => SkinId is "winamp" or "ultra" or "jukebox" or "jet" or "aimp" or "nokia" or "walkman" or "wsz" or "sony";
    private static Visibility Vis(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
    private void RefreshSkin()
    {
        var target = _preferences.Resolve(_music);
        if (target == PlayerSkin.Imported && !EnsureArchive()) target = PlayerSkin.Modern;
        bool change = target != _skin;
        var old = _skin;
        _skin = target;
        bool modern = IsModern;
        bool video = !IsPhone && !modern;
        WelcomePanel.Visibility = Vis(modern);
        Welcome.Visibility = Vis(modern && Current == null);
        AudioCard.Visibility = Vis(modern && Current != null);
        OpenTop.Visibility = Vis(Current != null || _items.Count > 0);
        Landscape.Visibility = Vis(modern);
        CinemaArt.Visibility = Vis(video);
        MusicArt.Visibility = Vis(IsPhone);
        if (change)
        {
            if (old != null && WindowState == WindowState.Normal && !_fullscreen)
                _sizes[old.Id] = new Size(Width,Height);
            if (IsPhone && !_players.ContainsKey(SkinId))
                _players[SkinId] = DeckState.Create(SkinId,SkinCommand);
            MusicArt.Child = IsPhone ? _players[SkinId] : null;
            if (video) CinemaArt.SkinId = SkinId;
            _movie = video ? new MovieControls(SkinId,SkinCommand) : null;
            MovieHeader.Child = _movie?.Header;
            MovieTransport.Child = _movie?.Transport;
            if (IsPhone || old?.Id is "winamp" or "ultra" or "jukebox" or "jet" or "aimp" or "nokia" or "walkman" or "wsz" or "sony") SetList(false);
            Frame.BorderBrush = PlayerSkin.Paint(SkinId switch {
                "classic"=>"#164CC0", "divx"=>"#555555", "dvd"=>"#6A6A6A", "modern"=>"#2C394B", _=>"#101015" });
            Frame.Background = PlayerSkin.Paint(SkinId switch { "classic"=>"#053EBB", "divx"=>"#FFFFFF", _=>"#000000" });
            ResizeForMode();
            LayoutSkin();
        }
        ApplyTheme();
        UpdateDeck();
    }

    private void ResizeForMode()
    {
        var preferred = SkinId switch
        {
            "wsz" => new Size(550,232),
            "sony" => new Size(600,366), "wmp10" => new Size(960,704),
            "winamp" => new Size(500,632), "ultra" => new Size(360,640), "jukebox" => new Size(420,560),
            "classic" => new Size(520,590), "divx" => new Size(786,548), "dvd" => new Size(1066,714),
            "wmp11" => new Size(960,702), "wmp12" => new Size(960,656), "real" => new Size(960,684),
            "kmp" or "gom" => new Size(960,650), "jet" => new Size(670,300), "aimp" => new Size(610,340),
            "nokia" or "walkman" => new Size(360,540),
            _ => new Size(1110,690)
        };
        var requested = _sizes.GetValueOrDefault(SkinId,preferred);
        var bounds = SystemParameters.WorkArea;
        var ratio = Math.Min(1,Math.Min((bounds.Height-10)/requested.Height,(bounds.Width-10)/requested.Width));
        var w = Math.Round(requested.Width*ratio); var h=Math.Round(requested.Height*ratio);
        double left=Left+(Width-w)/2, top=Top+(Height-h)/2;
        SetSkinMinimum();
        if (_fullscreen || WindowState != WindowState.Normal) return;
        Width=w;
        Height=h;
        if (!_testing && IsLoaded && double.IsFinite(left) && double.IsFinite(top))
        {
            var center=new Point(left+w/2,top+h/2);
            if (bounds.Contains(center))
            {
                left=Math.Clamp(left,bounds.Left,Math.Max(bounds.Left,bounds.Right-w));
                top=Math.Clamp(top,bounds.Top,Math.Max(bounds.Top,bounds.Bottom-h));
            }
            Left=left; Top=top;
        }
    }

    private void SetSkinMinimum()
    {
        var min = _fullscreen || _pictureInPicture ? new Size() : SkinId switch
        {
            "wsz"=>new Size(330,140),
            "sony"=>new Size(420,256), "wmp10"=>new Size(665,410),
            "winamp"=>new Size(300,379),"ultra"=>new Size(234,416),"jukebox"=>new Size(240,320),
            "wmp11" or "wmp12" or "real" or "kmp" or "gom"=>new Size(690,400),
            "jet" or "aimp"=>new Size(460,220),"nokia" or "walkman"=>new Size(260,390),
            "classic"=>new Size(350,322),"dvd"=>new Size(710,372),"divx"=>new Size(450,302),_=>new Size(760,460)
        };
        MinWidth=min.Width;
        MinHeight=min.Height;
    }

    private void LayoutSkin()
    {
        if (_pictureInPicture) { LayoutPictureInPicture(); return; }
        Header.Visibility = Vis(!_fullscreen && IsModern);
        Controls.Visibility = Vis(IsModern);
        MovieHeader.Visibility = Vis(!_fullscreen && _movie != null);
        MovieTransport.Visibility = Vis(_movie != null);
        Frame.BorderThickness=new Thickness(_fullscreen || IsPhone?0:1);
        int inset = _fullscreen ? 0 : SkinId switch { "classic"=>6, "divx"=>3, _=>0 };
        Stage.Margin = new Thickness(inset, 0, inset, 0);
        ResizeSkin();
    }
    private void ResizeSkin()
    {
        double w=ActualWidth>0?ActualWidth:Width;
        _movie?.Resize(w);
        ArrangePlaylist();
        var original=WindowChrome.GetWindowChrome(this);
        double caption = _fullscreen ? 0 : SkinId switch
        {
            "wsz"=>Math.Clamp(w*.045,11,34),
            "winamp"=>Math.Clamp(w*.044,10,24), "ultra"=>18,"jukebox"=>Math.Clamp(w*.068,12,28),
            "classic"=>_movie!.Header.Height*.44, "dvd"=>_movie!.Header.Height*.48,
            "jet" or "aimp" or "nokia" or "walkman" or "sony"=>18,
            "wmp10" or "wmp11" or "real"=>_movie!.Header.Height*.5,
            "divx" or "kmp" or "gom" or "wmp12"=>_movie!.Header.Height-3, _=>49
        };
        double border = _fullscreen ? 0 : IsModern ? 6 : 3;
        if(original==null || Math.Abs(original.CaptionHeight-caption)<.5 && original.ResizeBorderThickness.Top==border)return;
        var chrome=(WindowChrome)original.Clone();
        chrome.CaptionHeight=caption;
        chrome.ResizeBorderThickness=new Thickness(border);
        WindowChrome.SetWindowChrome(this,chrome);
    }

    private void ArrangePlaylist()
    {
        if (Playlist==null) return;
        bool overlay = IsPhone;
        Grid.SetColumn(Playlist,overlay?1:2);
        Playlist.HorizontalAlignment=HorizontalAlignment.Right;
        Playlist.Width = Math.Min(295, Math.Max(190, (ActualWidth>0?ActualWidth:Width) - (overlay?16:230)));
    }
    private void UpdateModes()
    {
        var inactive=IsModern && _displayedTheme is {} palette ? CustomTheme.TextOn(palette.Chrome) : Muted;
        ShuffleButton.Foreground = _shuffle ? PlayFace.Background : inactive;
        RepeatButton.Foreground = _repeat > 0 ? PlayFace.Background : inactive;
        UpdateDeck();
    }
    private void UpdateDeck()
    {
        if (_movie == null && MusicArt.Child is not Canvas) return;
        var current=Current;
        var state=new DeckState {
            FilePath=current is { IsLocal:true, IsAudio:true } ? current.Source : "",
            Title=current?.Title ?? "CC Player",
            Next=(_index>=0 && _index+1<_items.Count)?_items[_index+1].Title:"",
            Elapsed=current==null?"00:00":Elapsed.Text,Duration=current==null?"00:00":Duration.Text,
            Progress=current==null?0:Timeline.Value/Math.Max(1,Timeline.Maximum),
            Rate=_active?_info.Rate:"-- kHz",Bitrate=_active?_info.Bitrate:"-- Kbps",
            Format=current?.Kind??"",Volume=Volume.Value/Volume.Maximum,Muted=_mute,Active=_active,
            Status=Status.Visibility==Visibility.Visible ? Status.Text:"",
            Playing=_active && _engine?.State==PlaybackState.Playing,Shuffle=_shuffle,Repeat=_repeat,
            Items=_deckItems??=_items.Select(i=>i.Title).ToArray(),Index=_index,Bands=_bands,Preamp=_preamp,EqEnabled=_eqEnabled
        };
        if (MusicArt.Child is ArchiveDeck archive) archive.Update(state);
        else if (MusicArt.Child is Canvas canvas) state.Draw(canvas);
        _movie?.Update(state);
    }

    private void ApplyEqualizer()
    {
        _engine?.Equalize(!_eqEnabled || (_preamp==0 && _bands.All(x=>x==0)) ? null : _bands,_preamp);
        UpdateDeck();
    }
    internal void SkinCommand(string key,double value=0)
    {
        var e=new RoutedEventArgs();
        if(key.StartsWith("band",StringComparison.Ordinal) && int.TryParse(key.AsSpan(4),out var band) && band is >=0 and <10)
        {
            _bands[band]=(float)Math.Clamp(value,-12,12);
            _eqEnabled=true; ApplyEqualizer(); return;
        }
        switch(key)
        {
            case "toggle": PlayPause(this,e); break;
            case "play": if(!_active) PlayPause(this,e); else _engine?.Pause(false); break;
            case "pause": if(_active)_engine?.Pause(true); break;
            case "stop": StopPlayback();break;
            case "next": Move(1);break;
            case "prev": Move(-1);break;
            case "open": ChooseFiles(true);break;
            case "folder": AddFolder(this,e);break;
            case "video": case "music": case "photo": ChooseCategory(key);break;
            case "mute": Mute(this,e);break;
            case "volume": _mute=false;Volume.Value=Volume.Maximum*Math.Clamp(value,0,1);SyncVolume();break;
            case "seek":
                if(_active && _engine?.Seekable==true)
                {
                    var pos=(long)(_engine.Length*Math.Clamp(value,0,1));
                    UserSeek(pos); Timeline.Value=pos; Elapsed.Text=Clock(pos);
                }
                break;
            case "eq": ShowEqualizer();break;
            case "eqtoggle": _eqEnabled=!_eqEnabled;ApplyEqualizer();break;
            case "eqreset": Array.Clear(_bands);_preamp=0;_eqEnabled=true;ApplyEqualizer();break;
            case "preamp": _preamp=(float)Math.Clamp(value,-12,12);_eqEnabled=true;ApplyEqualizer();break;
            case "shuffle": Shuffle(this,e);break;
            case "repeat": Repeat(this,e);break;
            case "list": ToggleList(this,e);break;
            case "select": Start((int)value);break;
            case "remove": if(value>=0 && value<_items.Count)Queue.SelectedIndex=(int)value;RemoveItem(this,e);break;
            case "save": SaveList(this,e);break;
            case "clear": ClearList(this,e);break;
            case "audio": TrackMenu(Stage,true);break;
            case "captions": TrackMenu(Stage,false);break;
            case "settings": PreferencesDialog(false);break;
            case "about": ShowAbout(this,e);break;
            case "options": OptionsMenu(Stage,e);break;
            case "minimize": Minimize(this,e);break;
            case "maximize": Maximize(this,e);break;
            case "close": Close();return;
            case "fullscreen": ToggleFull();break;
            case "files": case "view": case "controls": case "tools": SkinMenu(key);break;
        }
        UpdateDeck();
    }

    private void SkinMenu(string key)
    {
        var menu = new ContextMenu();
        var e = new RoutedEventArgs();
        void Entry(string title,string action) => Add(menu,title,()=>SkinCommand(action));
        if (key=="files")
        {
            Entry("Open files...    Ctrl+O","open");
            Add(menu,"Open stream...    Ctrl+U",()=>OpenStream(this,e));
            Entry("Add folder...","folder");
            Entry("Save playlist...","save");
            Entry("Exit","close");
        }
        if (key=="view")
        {
            Entry("Playlist    Ctrl+L","list");
            Entry("Full screen    F11","fullscreen");
            Entry("Choose skins...    Ctrl+,","settings");
        }
        if (key=="controls")
        {
            Entry("Play / pause    Space","toggle");
            Entry("Stop","stop");Entry("Previous","prev");Entry("Next","next");
            Entry("Shuffle","shuffle");Entry("Repeat","repeat");
            Add(menu,"Speed",()=>SpeedMenu(Stage,e));
        }
        if (key=="tools")
        {
            Entry("Settings...    Ctrl+,","settings");
            Entry("Equalizer","eq");Entry("Audio tracks","audio");Entry("Subtitles","captions");
            Entry("More options","options");
        }
        Popup(Stage,menu);
    }
    private void ChooseCategory(string key)
    {
        if (key!="photo")
        {
            var group=key=="music"?MediaFiles.AudioExtensions:MediaFiles.VideoExtensions;
            var dialog=new OpenFileDialog { Multiselect=true, Filter=(key=="music"?"Music":"Videos")+"|"+string.Join(';',group.Select(x=>"*"+x)) };
            if(dialog.ShowDialog(this)==true) Import(dialog.FileNames,true);
            return;
        }
        var photo=new OpenFileDialog { Filter="Photos|*.png;*.jpg;*.jpeg;*.bmp;*.gif" };
        if(photo.ShowDialog(this)!=true)return;
        try
        {
            var bitmap=new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.DecodePixelWidth=1920;
            bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.UriSource=new Uri(photo.FileName);
            bitmap.EndInit();
            new Window { Title=photo.SafeFileName, Owner=this,Background=Brushes.Black, Width=Width, Height=Height,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=new Image { Source=bitmap, Stretch=Stretch.Uniform } }.ShowDialog();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FormatException or UnauthorizedAccessException)
        { Notice("Could not open this picture."); }
    }
}
