using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private CustomTheme? _savedTheme;
    private CustomTheme? _displayedTheme;
    private readonly List<Action> _restoreTheme = [];
    private static string ThemePath => Path.Combine(PlayerData.Root,"theme.json");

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

    private void ApplyTheme()
    {
        bool show=IsModern && _look.Wallpaper && Wallpaper.Source!=null;
        Wallpaper.Visibility=WallpaperShade.Visibility=Vis(show);
        PaintTheme(SkinId=="custom" ? ReadTheme() : IsModern ? _look.Light ? Scenery.Day : Scenery.Night : null);
    }

    private void PaintTheme(CustomTheme? theme)
    {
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
        Set(Header,Panel.BackgroundProperty,chrome);
        Set(Controls,Border.BackgroundProperty,chrome);
        Set(Backdrop,Panel.BackgroundProperty,theme.CanvasBrush());
        Landscape.Palette=theme;
        var dim=(Color)ColorConverter.ConvertFromString(theme.Backdrop);
        dim.A=236;
        var clear=dim;
        clear.A=22;
        WallpaperShade.Background=new LinearGradientBrush(dim,clear,0)
            { GradientStops={new GradientStop(dim,.23)} };
        Set(UrlButton,Control.ForegroundProperty,stage);
        Set(UrlButton,Control.BackgroundProperty,PlayerSkin.Paint(stage==Brushes.White?"#283F617D":"#75FFFFFF"));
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
            Owner = owner, Title = "Custom theme", Width = 574,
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
        var stage = new Border { Child = hero };
        var play = new TextBlock { Text = "▶", FontSize = 14, FontFamily = new("Segoe UI Symbol"),
            TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var face = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16),
            Child = play, Margin = new Thickness(0,7,0,7) };
        var controls = new Border { Child = face };
        panel.Children.Add(header);
        panel.Children.Add(stage);
        panel.Children.Add(controls);

        var fields = new List<TextBox>();
        var swatches = new List<Button>();
        var warning = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0,12,0,0), MinHeight = 36, FontSize = 13 };
        var presets = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,10,0,8) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var current = ReadTheme();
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
        panel.Children.Add(warning);
        panel.Children.Add(actions);
        const string filter = "CC Player theme (*.json)|*.json";
        var export = Command(actions,"Export…",() =>
        {
            var file = new SaveFileDialog { Filter = filter, FileName = "CC Player theme.json", DefaultExt = ".json" };
            if (file.ShowDialog(editor) != true) return;
            try { current.Save(file.FileName); warning.Text = "Theme exported."; }
            catch (Exception ex) when (ThemeFileError(ex)) { warning.Text = "Cannot save there. Choose a different folder."; }
        });
        Command(actions,"Cancel",editor.Close).IsCancel = true;
        var save = Command(actions,"Save theme",() =>
        {
            try
            {
                if (!_testing) current.Save(ThemePath);
                _savedTheme = current;
                editor.DialogResult = true;
            }
            catch (Exception ex) when (ThemeFileError(ex)) { warning.Text = "Could not write the theme to your player profile."; }
        },true);
        save.IsDefault = true;
        var import = Command(actions,"Import…",ImportTheme);
        actions.Children.Remove(import);
        actions.Children.Insert(0,import);
        void ImportTheme()
        {
            var file = new OpenFileDialog { Filter = filter };
            if (file.ShowDialog(editor) != true) return;
            try { SelectTheme(CustomTheme.Load(file.FileName)); }
            catch (Exception ex) when (ThemeFileError(ex)) { warning.Text = "Choose a valid CC Player theme file up to 4 KB."; }
        }
        Command(presets,"Ocean",()=>SelectTheme(CustomTheme.Default));
        Command(presets,"Sunset",()=>SelectTheme(CustomTheme.Dusk));
        Command(presets,"Daylight",()=>SelectTheme(CustomTheme.Day));

        void RefreshPreview()
        {
            if (updating) return;
            save.IsEnabled = export.IsEnabled = fields.All(f=>CustomTheme.IsColor(f.Text));
            if (!save.IsEnabled) { warning.Text = "Enter six hexadecimal digits after # for each color."; return; }
            warning.Text = "Saving updates the Custom theme separately. Choose Custom and save in Settings to use it.";
            current = new(fields[0].Text,fields[1].Text,fields[2].Text,fields[3].Text);
            for (int i=0;i<fields.Count;i++) swatches[i].Background = PlayerSkin.Paint(fields[i].Text);
            header.Background = controls.Background = PlayerSkin.Paint(current.Chrome);
            header.Foreground = CustomTheme.TextOn(current.Chrome);
            title.Foreground = CustomTheme.TextOn(current.Backdrop);
            stage.Background = current.CanvasBrush();
            face.Background = open.Background = PlayerSkin.Paint(current.Accent);
            play.Foreground = open.Foreground = CustomTheme.TextOn(current.Accent);
            if (SkinId == "custom") PaintTheme(current);
        }

        void SelectTheme(CustomTheme theme)
        {
            updating = true;
            fields[0].Text = theme.Accent;
            fields[1].Text = theme.Chrome;
            fields[2].Text = theme.Backdrop;
            fields[3].Text = theme.Glow;
            updating = false;
            RefreshPreview();
        }
        foreach (var field in fields) field.TextChanged += (_,_)=>RefreshPreview();
        SelectTheme(current);
        BanglaUi.Apply(editor,InBangla);
        try { return editor.ShowDialog() == true; }
        finally { ApplyTheme(); }
    }
}
