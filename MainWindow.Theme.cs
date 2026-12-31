using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private CustomTheme? _savedTheme;
    private CustomTheme? _displayedTheme;
    private readonly List<Action> _restoreTheme = [];
    private static string ThemePath => Path.Combine(PlayerData.Root,"theme.json");
    private static string PhotoPath(string key) => Path.Combine(PlayerData.Root,"designer-"+Guid.ParseExact(key,"N").ToString("N")+".png");
    private string? _photoKey;
    private BitmapSource? _savedPhoto;

    internal (CustomTheme Colors,ImageSource? Photo) PreviewDesign(string id)
    {
        if(id=="gold") return (Scenery.Gold,_look.Wallpaper?Wallpaper.Source:null);
        if(id=="modern") return (_look.Light?Scenery.Day:Scenery.Night,_look.Wallpaper?Wallpaper.Source:null);
        var design=ReadTheme();
        return (design,ReadPhoto(design)??(_look.Wallpaper?Wallpaper.Source:null));
    }

    private BitmapSource? ReadPhoto(CustomTheme theme)
    {
        if(theme.PhotoKey==null) return null;
        if(_photoKey==theme.PhotoKey) return _savedPhoto;
        _photoKey=theme.PhotoKey;
        _savedPhoto=null;
        if(!_testing)
        {
            try { _savedPhoto=LookSettings.ReadImage(PhotoPath(_photoKey)); }
            catch(Exception e) when(ImageFailure(e)) { }
        }
        return _savedPhoto;
    }

    private CustomTheme ReadTheme()
    {
        if (_savedTheme != null) return _savedTheme;
        try
        {
            if (!_testing && File.Exists(ThemePath)) return _savedTheme = CustomTheme.Load(ThemePath);
        }
        catch (Exception ex) when (ThemeFileError(ex)) { }
        return _savedTheme = CustomTheme.Default;
    }

    private static bool ThemeFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException;

    private void SaveDesign(CustomTheme theme,BitmapSource? photo)
    {
        var previous=ReadTheme().PhotoKey;
        if(!_testing)
        {
            bool fresh=theme.PhotoKey!=null && theme.PhotoKey!=previous && photo!=null;
            if(fresh) LookSettings.SaveImage(photo!,PhotoPath(theme.PhotoKey!));
            try { theme.Save(ThemePath); }
            catch
            {
                if(fresh) File.Delete(PhotoPath(theme.PhotoKey!));
                throw;
            }
            if(previous!=null && previous!=theme.PhotoKey)
            {
                try { File.Delete(PhotoPath(previous)); }
                catch(Exception ex) when (ThemeFileError(ex)) { Notice("The previous background could not be removed."); }
            }
        }
        _photoKey=theme.PhotoKey;
        _savedPhoto=photo;
        _savedTheme=theme;
    }

    private void ApplyTheme()
    {
        var theme=SkinId switch
        {
            "custom"=>ReadTheme(), "gold"=>Scenery.Gold,
            "modern"=>_look.Light?Scenery.Day:Scenery.Night, _=>null
        };
        PaintTheme(theme,theme==null?null:ReadPhoto(theme));
    }

    internal void PaintTheme(CustomTheme? theme,BitmapSource? photo=null)
    {
        bool show=IsModern && photo==null && _look.Wallpaper && Wallpaper.Source!=null;
        DesignerPhoto.Source=photo;
        DesignerPhoto.Visibility=Vis(photo!=null);
        Wallpaper.Visibility=Vis(show);
        WallpaperShade.Visibility=Vis(show||photo!=null);
        if (_displayedTheme == theme) return;
        foreach (var action in _restoreTheme) action();
        _restoreTheme.Clear();
        _displayedTheme = theme;
        if (theme == null) return;

        void Set(DependencyObject target, DependencyProperty property, object value)
        {
            var original = target.ReadLocalValue(property);
            target.SetValue(property,value);
            _restoreTheme.Add(() =>
            {
                // A state change (for instance shuffle) can supersede a color.
                if (!Equals(target.ReadLocalValue(property),value)) return;
                if (original == DependencyProperty.UnsetValue) target.ClearValue(property);
                else target.SetValue(property,original);
            });
        }
        void Tint(DependencyObject node, Brush color)
        {
            if (node is Button button) Set(button,Control.ForegroundProperty,color);
            else if (node is TextBlock text) Set(text,TextBlock.ForegroundProperty,color);
            else if (node is Panel or Decorator)
                foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                    Tint(child,color);
        }

        var accent = PlayerSkin.Paint(theme.Accent);
        var chrome = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(theme.Chrome),
            (Color)ColorConverter.ConvertFromString(theme.Backdrop),98);
        chrome.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(theme.Chrome),.8));
        var text = CustomTheme.TextOn(theme.Chrome);
        var stage = CustomTheme.TextOn(theme.Backdrop);
        var glyph = CustomTheme.TextOn(theme.Accent);
        if(theme.Layout=="Top")
        {
            Set(PictureArea,Grid.RowProperty,2);
            Set(Controls,Grid.RowProperty,1);
            Set(Root.RowDefinitions[1],RowDefinition.HeightProperty,GridLength.Auto);
            Set(Root.RowDefinitions[2],RowDefinition.HeightProperty,new GridLength(1,GridUnitType.Star));
        }
        if(theme.Layout=="Compact")
        {
            Set(ControlRack,FrameworkElement.MarginProperty,new Thickness(16,2,16,4));
            Set(Transport,FrameworkElement.MarginProperty,new Thickness());
            Set(Transport,FrameworkElement.HeightProperty,42d);
            Set(PlayButton,FrameworkElement.LayoutTransformProperty,new ScaleTransform(.82,.82));
        }
        var align=Enum.Parse<HorizontalAlignment>(theme.Alignment);
        Set(WelcomeTitle,TextBlock.FontSizeProperty,(double)theme.TitleSize);
        Set(WelcomeTitle,TextBlock.TextAlignmentProperty,Enum.Parse<TextAlignment>(theme.Alignment));
        Set(WelcomeTitle,FrameworkElement.HorizontalAlignmentProperty,align);
        Set(WelcomeHint,FrameworkElement.HorizontalAlignmentProperty,align);
        Set(WelcomeButtons,FrameworkElement.HorizontalAlignmentProperty,align);
        Set(AudioCard,FrameworkElement.HorizontalAlignmentProperty,align);
        foreach(FrameworkElement child in AudioCard.Children) Set(child,FrameworkElement.HorizontalAlignmentProperty,align);
        Set(DesignerPhoto,Image.StretchProperty,theme.FitPhoto?Stretch.Uniform:Stretch.UniformToFill);
        Set(DesignerPhoto,UIElement.OpacityProperty,theme.PhotoStrength/100d);
        Set(AudioBadge,TextBlock.ForegroundProperty,accent);
        Set(PlayFace,UIElement.EffectProperty,new System.Windows.Media.Effects.DropShadowEffect {
            Color=((SolidColorBrush)accent).Color, BlurRadius=19, ShadowDepth=0, Opacity=.35 });
        if(theme==Scenery.Gold)
        {
            var drawing=new GeometryDrawing(new LinearGradientBrush(Colors.LemonChiffon,Color.FromRgb(186,121,41),60),null,
                Geometry.Parse("M 1,13 V 87 Q 2,100 15,93 L 88,56 Q 101,50 88,43 L 15,6 Q 2,0 1,13 Z M 23,32 L 23,68 L 60,50 Z"));
            Set(HeaderLogo,Image.SourceProperty,new DrawingImage(drawing));
            Set(Controls,Border.BorderBrushProperty,PlayerSkin.Paint("#526442"));
        }
        Set(Header,Panel.BackgroundProperty,chrome);
        Set(Controls,Border.BackgroundProperty,chrome);
        Set(Backdrop,Panel.BackgroundProperty,theme.CanvasBrush());
        Landscape.Palette=theme;
        var dim=(Color)ColorConverter.ConvertFromString(theme.Backdrop);
        dim.A=182;
        var clear=dim;
        clear.A=22;
        WallpaperShade.Background=align==HorizontalAlignment.Center
            ?new SolidColorBrush(dim)
            :new LinearGradientBrush(dim,clear,align==HorizontalAlignment.Right?180:0)
            { GradientStops={new GradientStop(dim,.28)} };
        Set(UrlButton,Control.ForegroundProperty,stage);
        Set(UrlButton,Control.BackgroundProperty,PlayerSkin.Paint(stage==Brushes.White?"#283F617D":"#75FFFFFF"));
        Set(MediaCenterButton,Control.ForegroundProperty,stage);
        Set(MediaCenterButton,Control.BackgroundProperty,UrlButton.Background);
        Set(MediaCenterButton,Control.BorderBrushProperty,PlayerSkin.Paint(theme==Scenery.Gold?"#91794D":"#65778E"));
        Set(UrlButton,Control.BorderBrushProperty,MediaCenterButton.BorderBrush);
        Set(WelcomeTitle,TextBlock.ForegroundProperty,stage);
        Set(WelcomeHint,TextBlock.ForegroundProperty,stage);
        Set(AudioTitle,TextBlock.ForegroundProperty,stage);
        Set(AudioDetails,TextBlock.ForegroundProperty,stage);
        Set(FileButton,Control.BackgroundProperty,accent);
        Set(FileButton,Control.ForegroundProperty,glyph);
        Set(PlayFace,Border.BackgroundProperty,accent);
        Set(PlayGlyph,System.Windows.Shapes.Shape.FillProperty,glyph);
        Tint(Header,text);
        Tint(Controls,text);
        if (_shuffle) ShuffleButton.Foreground = accent;
        if (_repeat != 0) RepeatButton.Foreground = accent;
        if (Playlist.IsVisible) ListButton.Foreground = accent;
        var track = new SolidColorBrush(text == Brushes.White ? Colors.White : Colors.Black) { Opacity = .32 };
        Controls.Resources["TransportAccent"] = accent;
        Controls.Resources["TrackBase"] = track;
        _restoreTheme.Add(() =>
        {
            Controls.Resources.Remove("TransportAccent");
            Controls.Resources.Remove("TrackBase");
            UpdateModes();
            ListButton.Foreground = Playlist.IsVisible ? Accent : (Brush)FindResource("Ink");
        });
    }

    private sealed class PickerOwner(Window window) : Forms.IWin32Window
    {
        public IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(window).Handle;
    }

    internal bool EditTheme(Window owner)
    {
        var panel = new StackPanel { Margin = new Thickness(22,18,22,18) };
        var editor = new Window
        {
            Owner = owner, Title = "Skin designer", Width = 654,
            MaxWidth = SystemParameters.WorkArea.Width, MaxHeight = SystemParameters.WorkArea.Height,
            Style = (Style)FindResource("BaseWindow"), ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        var header = new TextBlock { Text = "CC Player", FontSize = 14, FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(14,7,0,7) };
        var title = new TextBlock { Text = "Cloud Core Media Player", FontSize = 22, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0,0,0,10) };
        var open = new Button { Content = "Open files", HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false, Focusable = false, Padding = new Thickness(18,0,18,0) };
        var hero = new StackPanel { Margin = new Thickness(28,16,28,16) };
        hero.Children.Add(title);
        hero.Children.Add(open);
        var previewImage=new Image { IsHitTestVisible=false };
        var sample=new Grid { Height=122,ClipToBounds=true };
        var art=new Scenery();
        var shade=new Border();
        sample.Children.Add(art);
        sample.Children.Add(previewImage);
        sample.Children.Add(shade);
        sample.Children.Add(hero);
        var stage = new Border { Child = sample };
        var play = new TextBlock { Text = "▶", FontSize = 14, FontFamily = new("Segoe UI Symbol"),
            TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var face = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16),
            Child = play, Margin = new Thickness(0,7,0,7) };
        var controls = new Border { Child = face };
        var demo=new DockPanel();
        DockPanel.SetDock(controls,Dock.Bottom);
        demo.Children.Add(controls);
        demo.Children.Add(stage);
        panel.Children.Add(header);
        panel.Children.Add(demo);

        var fields = new List<TextBox>();
        var swatches = new List<Button>();
        var warning = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0,12,0,0), MinHeight = 36, FontSize = 13 };
        var presets = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,10,0,8) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var current = ReadTheme();
        BitmapSource? photo=ReadPhoto(current);
        string? photoKey=photo==null?null:current.PhotoKey;
        bool updating = false;
        Button Command(StackPanel row,string name,Action action,bool primary=false)
        {
            var button = VideoButton(name,action,primary);
            button.Margin = new Thickness(0,0,7,0);
            button.Height = 34;
            button.Padding = new Thickness(13,0,13,0);
            row.Children.Add(button);
            return button;
        }
        panel.Children.Add(presets);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (string name in new[]{"Accent","Controls","Background","Glow"})
        {
            var row = new DockPanel { LastChildFill = false, Margin = new Thickness(0,4,0,4) };
            var field = new TextBox { Width = 90, MaxLength = 7, Padding = new Thickness(7,4,7,4),
                FontFamily = new("Consolas"), VerticalContentAlignment = VerticalAlignment.Center,
                CharacterCasing = CharacterCasing.Upper, Background = (Brush)FindResource("Panel"),
                Foreground = (Brush)FindResource("Ink"), CaretBrush = Accent };
            var swatch = new Button { Width = 36, Height = 30, ToolTip = $"Choose {name.ToLowerInvariant()} color",
                BorderBrush = Muted, BorderThickness = new Thickness(1), Margin = new Thickness(7,0,0,0) };
            AutomationProperties.SetName(field,name+" color");
            AutomationProperties.SetName(swatch,swatch.ToolTip.ToString()!);
            swatch.Click += (_,_) =>
            {
                using var picker = new Forms.ColorDialog { FullOpen = true };
                if (CustomTheme.IsColor(field.Text)) picker.Color = System.Drawing.ColorTranslator.FromHtml(field.Text);
                if (picker.ShowDialog(new PickerOwner(editor)) == Forms.DialogResult.OK)
                    field.Text = $"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}";
            };
            fields.Add(field);
            swatches.Add(swatch);
            row.Children.Add(new TextBlock { Text = name, Width = 100, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(field);
            row.Children.Add(swatch);
            grid.Children.Add(row);
        }
        panel.Children.Add(grid);
        var arrangement=new System.Windows.Controls.Primitives.UniformGrid { Columns=2,Margin=new Thickness(0,6,0,0) };
        void Option(string name,Control input)
        {
            var row=new DockPanel { Margin=new Thickness(0,4,21,4) };
            row.Children.Add(new TextBlock { Text=name,VerticalAlignment=VerticalAlignment.Center,Width=100 });
            AutomationProperties.SetName(input,name);
            row.Children.Add(input);
            arrangement.Children.Add(row);
        }
        var layout=new ComboBox { ItemsSource=new[]{"Bottom","Top","Compact"}, Height=30,Padding=new Thickness(6) };
        var alignment=new ComboBox { ItemsSource=new[]{"Left","Center","Right"}, Height=30,Padding=new Thickness(6) };
        var font=new Slider { Minimum=24, Maximum=48,TickFrequency=1,IsSnapToTickEnabled=true };
        var opacity=new Slider { Minimum=10, Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true };
        Option("Control bar",layout);
        Option("Home text",alignment);
        Option("Title size",font);
        Option("Photo opacity",opacity);
        panel.Children.Add(arrangement);
        var photos=new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,8,0,0) };
        var fit=new CheckBox { Content="Fit entire photo", VerticalAlignment=VerticalAlignment.Center, Foreground=Foreground,
            Margin=new Thickness(8,0,0,0) };
        panel.Children.Add(photos);
        panel.Children.Add(warning);
        panel.Children.Add(actions);
        const string filter = "CC Player theme (*.json)|*.json";
        var export = Command(actions,"Export…",() =>
        {
            var file = new SaveFileDialog { Filter = filter, FileName = "CC Player theme.json", DefaultExt = ".json" };
            if (file.ShowDialog(editor) != true) return;
            try { (current with { PhotoKey=null }).Save(file.FileName); warning.Text = "Colors and layout exported. Photos stay on this PC."; }
            catch (Exception ex) when (ThemeFileError(ex)) { warning.Text = "Cannot save there. Choose a different folder."; }
        });
        Command(actions,"Cancel",editor.Close).IsCancel = true;
        var save = Command(actions,"Save theme",() =>
        {
            try
            {
                SaveDesign(current,photo);
                editor.DialogResult = true;
            }
            catch (Exception ex) when (ThemeFileError(ex)||ImageFailure(ex)) { warning.Text = "Could not write the theme to your player profile."; }
        },true);
        save.IsDefault = true;
        var import = Command(actions,"Import…",ImportTheme);
        actions.Children.Remove(import);
        actions.Children.Insert(0,import);
        void ImportTheme()
        {
            var file = new OpenFileDialog { Filter = filter };
            if (file.ShowDialog(editor) != true) return;
            try { SelectTheme(CustomTheme.Load(file.FileName) with { PhotoKey=null }); }
            catch (Exception ex) when (ThemeFileError(ex)) { warning.Text = "Choose a valid CC Player theme file up to 4 KB."; }
        }
        Command(presets,"Ocean",()=>SelectTheme(CustomTheme.Default,true));
        Command(presets,"Sunset",()=>SelectTheme(CustomTheme.Dusk,true));
        Command(presets,"Daylight",()=>SelectTheme(CustomTheme.Day,true));
        Command(presets,"Gold",()=>SelectTheme(Scenery.Gold,true));
        Command(photos,"Choose photo…",()=>
        {
            var file=new OpenFileDialog { Filter="Images|*.png;*.jpg;*.jpeg;*.bmp",AddToRecent=false };
            if(file.ShowDialog(editor)!=true) return;
            try
            {
                photo=LookSettings.ReadImage(file.FileName);
                photoKey=Guid.NewGuid().ToString("N");
                RefreshPreview();
            }
            catch(Exception e) when(ImageFailure(e)) { warning.Text="Choose a PNG, JPG or BMP up to 40 MB and 48 megapixels."; }
        });
        Command(photos,"Remove photo",()=>{photo=null;photoKey=null;RefreshPreview();});
        photos.Children.Add(fit);

        void RefreshPreview()
        {
            if (updating) return;
            save.IsEnabled = export.IsEnabled = fields.All(f=>CustomTheme.IsColor(f.Text));
            if (!save.IsEnabled) { warning.Text = "Enter six hexadecimal digits after # for each color."; return; }
            warning.Text = "Save theme updates Custom. Export shares the layout and colors without your photo.";
            current = new(fields[0].Text,fields[1].Text,fields[2].Text,fields[3].Text)
            {
                Layout=layout.SelectedItem as string??"Bottom",Alignment=alignment.SelectedItem as string??"Left",
                TitleSize=(int)font.Value,PhotoStrength=(int)opacity.Value,PhotoKey=photoKey,FitPhoto=fit.IsChecked==true
            };
            for (int i=0;i<fields.Count;i++) swatches[i].Background = PlayerSkin.Paint(fields[i].Text);
            header.Background = controls.Background = PlayerSkin.Paint(current.Chrome);
            header.Foreground = CustomTheme.TextOn(current.Chrome);
            title.Foreground = CustomTheme.TextOn(current.Backdrop);
            hero.HorizontalAlignment=Enum.Parse<HorizontalAlignment>(current.Alignment);
            open.HorizontalAlignment=hero.HorizontalAlignment;
            title.FontSize=current.TitleSize*.55;
            art.Palette=current;
            previewImage.Source=photo;
            previewImage.Opacity=current.PhotoStrength/100d;
            previewImage.Stretch=current.FitPhoto?Stretch.Uniform:Stretch.UniformToFill;
            fit.IsEnabled=opacity.IsEnabled=photo!=null;
            shade.Background=photo==null?null:PlayerSkin.Paint("#70"+current.Backdrop[1..]);
            DockPanel.SetDock(controls,current.Layout=="Top"?Dock.Top:Dock.Bottom);
            face.Width=face.Height=current.Layout=="Compact"?22:32;
            stage.Background = current.CanvasBrush();
            face.Background = open.Background = PlayerSkin.Paint(current.Accent);
            play.Foreground = open.Foreground = CustomTheme.TextOn(current.Accent);
            if (IsModern) PaintTheme(current,photo);
        }

        void SelectTheme(CustomTheme theme,bool colorsOnly=false)
        {
            updating = true;
            fields[0].Text = theme.Accent;
            fields[1].Text = theme.Chrome;
            fields[2].Text = theme.Backdrop;
            fields[3].Text = theme.Glow;
            if(!colorsOnly)
            {
                layout.SelectedItem=theme.Layout;
                alignment.SelectedItem=theme.Alignment;
                font.Value=theme.TitleSize;
                opacity.Value=theme.PhotoStrength;
                fit.IsChecked=theme.FitPhoto;
            }
            updating = false;
            RefreshPreview();
        }
        foreach (var field in fields) field.TextChanged += (_,_)=>RefreshPreview();
        layout.SelectionChanged+=(_,_)=>RefreshPreview();
        alignment.SelectionChanged+=(_,_)=>RefreshPreview();
        font.ValueChanged+=(_,_)=>RefreshPreview();
        opacity.ValueChanged+=(_,_)=>RefreshPreview();
        fit.Click+=(_,_)=>RefreshPreview();
        SelectTheme(current);
        BanglaUi.Apply(editor,InBangla);
        try { return editor.ShowDialog() == true; }
        finally { ApplyTheme(); }
    }
}
