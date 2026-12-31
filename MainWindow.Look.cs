using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private LookSettings _look = new();
    private static string ArchivePath => Path.Combine(PlayerData.Root,"winamp.wsz");
    private static bool ImageFailure(Exception e) => e is IOException or UnauthorizedAccessException or
        InvalidDataException or FormatException or ArgumentException or NotSupportedException or COMException;

    private void LookReady()
    {
        if (!_testing)
        {
            _look=LookSettings.Read();
            if (_look.Wallpaper)
            {
                try { Wallpaper.Source=LookSettings.ReadImage(LookSettings.BackgroundPath); }
                catch (Exception e) when (ImageFailure(e)) { _look=_look with { Wallpaper=false }; }
            }
        }
        ApplyTheme();
        ApplyTransparency();
        LocationChanged+=(_,_)=>HideHud();
        Deactivated+=(_,_)=>HideHud();
    }

    private void ChooseLook(object sender,RoutedEventArgs e)
    {
        var menu=new ContextMenu();
        AddLookTools(menu);
        Popup(sender,menu);
    }

    private void AddLookTools(ContextMenu menu)
    {
        Add(menu,"Modern Glass Pro   ·   Dark",()=>SetModern(false),SkinId=="modern"&&!_look.Light);
        Add(menu,"Modern Glass Pro   ·   Light",()=>SetModern(true),SkinId=="modern"&&_look.Light);
        Add(menu,"Black & Gold Premium",()=>UseSkin("gold"),SkinId=="gold");
        Add(menu,"Transparent window",()=>SaveAppearance(_look with { Transparent=!_look.Transparent }),_look.Transparent);
        Add(menu,"Audio visualizer",()=>SaveAppearance(_look with { Visualizer=!_look.Visualizer }),_look.Visualizer);
        Add(menu,"Choose wallpaper…",ChooseWallpaper);
        if (_look.Wallpaper) Add(menu,"Remove wallpaper",()=>
        {
            SaveAppearance(_look with { Wallpaper=false });
            Wallpaper.Source=null;
            try { if (!_testing) File.Delete(LookSettings.BackgroundPath); }
            catch(Exception e) when(ImageFailure(e)) { Notice("Wallpaper hidden. The local copy could not be deleted."); }
        });
        Line(menu);
        Add(menu,"Skin store…",ShowGallery);
        Add(menu,"Skin designer…",()=>{if(EditTheme(this)) UseSkin("custom");});
        Add(menu,"Import Winamp skin (.wsz)…",ImportArchive);
        if (_players.ContainsKey("wsz") || !_testing && File.Exists(ArchivePath))
            Add(menu,"Use imported Winamp skin",()=>{if(EnsureArchive()) UseSkin("wsz");else Notice("Please import a valid Winamp skin.");},SkinId=="wsz");
        Add(menu,"All player skins…",()=>PreferencesDialog(false));
    }

    private void SaveAppearance(LookSettings next)
    {
        try
        {
            if (!_testing) LookSettings.Store(LookSettings.FilePath,JsonSerializer.SerializeToUtf8Bytes(next));
            _look=next;
            ApplyTheme();
            ApplyTransparency();
        }
        catch(Exception e) when(ThemeFileError(e)) { Notice("Could not save appearance settings."); }
    }

    private void UseSkin(string id)
    {
        bool audio=id=="wsz";
        var next=audio?_preferences with { Audio=id,AudioHome=true }:
            _preferences with { Audio=id,Video=id,AudioHome=false };
        try
        {
            if (_profilePath!=null) next=next.Commit(_profilePath,_preferences,!audio,true,true);
            PreviewSkins(next);
            if (audio && _music==false) Notice("Winamp skin saved. Open an audio file to use it.");
        }
        catch(Exception e) when(ThemeFileError(e)) { Notice("Unable to save the selected skin."); }
    }

    internal void SetModern(bool light)
    {
        SaveAppearance(_look with { Light=light });
        UseSkin("modern");
    }

    private void ChooseWallpaper()
    {
        var file=new OpenFileDialog { Title="Wallpaper", Filter="Images|*.png;*.jpg;*.jpeg;*.bmp" };
        if (file.ShowDialog(this)!=true) return;
        try
        {
            var source=LookSettings.ReadImage(file.FileName);
            if (!_testing) LookSettings.SaveImage(source,LookSettings.BackgroundPath);
            Wallpaper.Source=source;
            SaveAppearance(_look with { Wallpaper=true });
            if(!IsModern) UseSkin("modern");
        }
        catch(Exception ex) when(ImageFailure(ex)) { Notice("Choose a supported image under 40 MB and 48 megapixels."); }
    }

    private bool EnsureArchive()
    {
        if (_players.ContainsKey("wsz")) return true;
        if (_testing || App.IsVerification) return false;
        try
        {
            _players["wsz"]=new ArchiveDeck(WinampArchive.Read(WinampArchive.Bytes(ArchivePath)),SkinCommand);
            return true;
        }
        catch(Exception ex) when(ImageFailure(ex)) { return false; }
    }

    private void ImportArchive()
    {
        var file=new OpenFileDialog { Filter="Classic Winamp skins|*.wsz" };
        if (file.ShowDialog(this)!=true) return;
        try { InstallArchive(WinampArchive.Bytes(file.FileName)); }
        catch(Exception ex) when(ImageFailure(ex))
        { Notice("Choose a classic .wsz file under 8 MB containing main.bmp."); }
    }

    internal void InstallArchive(byte[] bytes)
    {
        var deck=new ArchiveDeck(WinampArchive.Read(bytes),SkinCommand);
        if (!_testing) LookSettings.Store(ArchivePath,bytes);
        _players["wsz"]=deck;
        if (SkinId=="wsz") MusicArt.Child=deck;
        UseSkin("wsz");
    }

    private void ShowGallery()
    {
        using var cancel=new CancellationTokenSource();
        var panel=new StackPanel { Margin=new Thickness(20) };
        var window=Dialog("Skin store",panel);
        window.Width=650;
        window.MaxWidth=SystemParameters.WorkArea.Width;
        window.MaxHeight=SystemParameters.WorkArea.Height;
        window.Closed+=(_,_)=>cancel.Cancel();
        var tabs=new StackPanel { Orientation=Orientation.Horizontal };
        var hint=new TextBlock { Margin=new Thickness(0,10,0,10),Foreground=Muted,TextWrapping=TextWrapping.Wrap };
        var cards=new System.Windows.Controls.Primitives.UniformGrid { Columns=3 };
        panel.Children.Add(new TextBlock { Text="Modern Glass Pro", FontSize=24, FontWeight=FontWeights.SemiBold });
        panel.Children.Add(tabs);
        panel.Children.Add(hint);
        panel.Children.Add(new ScrollViewer { Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            MaxHeight=Math.Min(420,SystemParameters.WorkArea.Height*.5) });
        int generation=0;
        void Render(LookPalette[] list)
        {
            hint.Text="Choose a palette to save it as Custom for music and video.";
            cards.Children.Clear();
            foreach(var theme in list)
            {
                var colors=theme.Colors;
                var column=new StackPanel();
                var glyph=new TextBlock { Text="\uE768",FontFamily=new("Segoe MDL2 Assets"),FontSize=17,HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center,Foreground=CustomTheme.TextOn(colors.Accent) };
                var circle=new Border { Child=glyph,Background=PlayerSkin.Paint(colors.Accent),CornerRadius=new CornerRadius(21),Width=42,Height=42 };
                column.Children.Add(new Border { Child=circle,Height=92,Background=colors.CanvasBrush(),CornerRadius=new CornerRadius(7,7,0,0) });
                column.Children.Add(new TextBlock { Text=theme.Name,Background=PlayerSkin.Paint(colors.Chrome),
                    Foreground=CustomTheme.TextOn(colors.Chrome),TextTrimming=TextTrimming.CharacterEllipsis,
                    Padding=new Thickness(9,9,9,9),FontWeight=FontWeights.SemiBold });
                var tile=new Button { Content=column,Height=133,Padding=new Thickness(),Margin=new Thickness(4),ToolTip=theme.Name };
                tile.SizeChanged+=(_,_)=>column.Width=Math.Max(1,tile.ActualWidth-2);
                tile.Click+=(_,_)=>
                {
                    try
                    {
                        var design=ReadTheme() with { Accent=colors.Accent,Chrome=colors.Chrome,
                            Backdrop=colors.Backdrop,Glow=colors.Glow };
                        SaveDesign(design,ReadPhoto(design));
                        UseSkin("custom");
                        window.Close();
                    }
                    catch(Exception e) when(ThemeFileError(e)) { hint.Text="Unable to save this theme."; }
                };
                cards.Children.Add(tile);
            }
        }
        tabs.Children.Add(VideoButton("Included",()=>{generation++;Render(LookPalette.Included);}));
        tabs.Children.Add(VideoButton("Online • GitHub",async ()=>
        {
            int request=++generation;
            hint.Text="Fetching the theme catalog…";
            try
            {
                var result=await LookPalette.Download(cancel.Token);
                if(request==generation && window.IsVisible) Render(result);
            }
            catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException or IOException)
            {
                if(request==generation && window.IsVisible) hint.Text="Online catalog unavailable. Choose an included theme or retry.";
            }
        },true));
        tabs.Children.Add(VideoButton("Close",window.Close));
        Render(LookPalette.Included);
        window.ShowDialog();
    }

    // Layer the top-level HWND. WPF AllowsTransparency would break native video hosting.
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    private static extern nint LookGetStyle(nint window,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]
    private static extern nint LookSetStyle(nint window,int index,nint value);
    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(nint window,uint key,byte alpha,uint flags);
    private bool _addedLayer;
    private void ApplyTransparency()
    {
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==0) return;
        const int layered=0x80000;
        nint style=LookGetStyle(hwnd,-20);
        if(_look.Transparent)
        {
            if((style & layered)==0) { LookSetStyle(hwnd,-20,style|layered); _addedLayer=true; }
            if(!SetLayeredWindowAttributes(hwnd,0,213,2)) Notice("Transparency is not available on this display.");
        }
        else if(_addedLayer)
        {
            SetLayeredWindowAttributes(hwnd,0,255,2);
            LookSetStyle(hwnd,-20,style & ~layered);
            _addedLayer=false;
        }
    }
}
