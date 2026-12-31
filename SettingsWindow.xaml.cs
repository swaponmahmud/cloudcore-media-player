using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public partial class SettingsWindow : Window
{
    internal SkinPreferences Selection { get; private set; }
    private readonly List<(bool Music, PlayerSkin Skin, Button Button, TextBlock Check)> _cards = [];
    private readonly List<Action> _updatePreviews = [];
    private readonly Action<SkinPreferences> _preview;
    private readonly SkinPreferences _initial;

    private readonly string? _profilePath;
    private readonly bool? _playingAudio;
    private bool _videoTouched, _audioTouched, _homeTouched;
    internal SettingsWindow(SkinPreferences choices, Action<SkinPreferences> preview, bool defaults,
        string? profilePath = null, bool? playingAudio = null)
    {
        InitializeComponent();
        _profilePath = profilePath;
        _playingAudio = playingAudio;
        if (playingAudio == true) MusicHeading.Text = "Audio player    /    Now playing";
        if (playingAudio == false) VideoHeading.Text = "Video player    /    Now playing";
        _initial = Selection = choices;
        _preview = preview;
        foreach (var s in PlayerSkin.Video) AddCard(s, false);
        foreach (var s in PlayerSkin.Audio) AddCard(s, true);
        RefreshCards();
        Tab(defaults);
        BanglaUi.Apply(this, MainWindow.InBangla);
        Loaded += (_,_)=>_updatePreviews.ForEach(refresh=>refresh());
        Activated += (_, _) => { if (FormatsPage.IsVisible) RegistrationStatus(); };
    }

    private void OpenPreferences(object sender, RoutedEventArgs e) => (Owner as MainWindow)?.EditPreferences(this);
    private void OpenDesigner(object sender, RoutedEventArgs e)
    {
        if (Owner is MainWindow home && home.EditTheme(this))
        {
            Selection = Selection with { Video = "custom", Audio = "custom" };
            _videoTouched = _audioTouched = true;
            _updatePreviews.ForEach(refresh=>refresh());
            RefreshCards();
            _preview(Selection);
        }
    }

    private void AddCard(PlayerSkin skin, bool audio)
    {
        FrameworkElement art;
        if (skin.Id is "modern" or "custom" or "gold")
        {
            var modern = new Grid { Width = 880, Height = 534 };
            var scene=new Scenery();
            var photo=new Image { IsHitTestVisible=false };
            var title=new TextBlock { Text="CC Player",FontWeight=FontWeights.SemiBold,FontSize=74,
                Margin=new Thickness(59,0,59,0),VerticalAlignment=VerticalAlignment.Center };
            var bar=new Border { Height=62 };
            modern.Children.Add(scene);
            modern.Children.Add(photo);
            modern.Children.Add(title);
            modern.Children.Add(bar);
            void Preview()
            {
                var (theme,source)=Owner is MainWindow player ? player.PreviewDesign(skin.Id) :
                    (skin.Id=="gold"?Scenery.Gold:skin.Id=="custom"?CustomTheme.Default:Scenery.Night,null);
                scene.Palette=theme;
                photo.Source=source;
                photo.Opacity=theme.PhotoStrength/145d;
                photo.Stretch=theme.FitPhoto?Stretch.Uniform:Stretch.UniformToFill;
                title.Foreground=CustomTheme.TextOn(theme.Backdrop);
                title.HorizontalAlignment=Enum.Parse<HorizontalAlignment>(theme.Alignment);
                title.FontSize=theme.TitleSize*1.8;
                bar.VerticalAlignment=theme.Layout=="Top"?VerticalAlignment.Top:VerticalAlignment.Bottom;
                bar.Height=theme.Layout=="Compact"?39:62;
                bar.Background=PlayerSkin.Paint(theme.Chrome);
                bar.Child=new Border { Height=bar.Height-20,Width=bar.Height-20,CornerRadius=new CornerRadius(25),
                    Background=PlayerSkin.Paint(theme.Accent) };
            }
            Preview();
            _updatePreviews.Add(Preview);
            art = modern;
        }
        else if (audio)
        {
            var player = DeckState.Create(skin.Id, (_,_)=>{});
            new DeckState {Title = "CC Player", Elapsed = "01:23", Duration = "04:18", Index = 0, Playing = true,
                Active = true, Volume = .69, Progress = .32, Rate = "44.1 kHz", Bitrate = "128 Kbps",
                Items = ["CC Player", "Playlist"] }.Draw(player);
            art = player;
        }
        else art = new MovieControls(skin.Id,(_,_)=>{}).Thumbnail();
        var panel = new Viewbox { Child = art, Stretch = Stretch.Uniform, ClipToBounds=true, IsHitTestVisible=false };
        var label = new DockPanel { Margin = new Thickness(8,8,7,8) };
        var check = new TextBlock { Text = "\uE73E", FontFamily = new("Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center,
            FontSize = 13, Foreground = (Brush)FindResource("Accent") };
        DockPanel.SetDock(check, Dock.Right);
        label.Children.Add(check);
        label.Children.Add(new TextBlock { Text = skin.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var stack = new Grid { ClipToBounds = true };
        stack.RowDefinitions.Add(new RowDefinition());
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.Children.Add(new Border { Background = Brushes.Black, Child = panel, CornerRadius = new CornerRadius(3) });
        Grid.SetRow(label, 1);
        stack.Children.Add(label);
        var button = new Button { Height = audio ? 187 : 154, Margin = new Thickness(5,0,5,9), Padding = new Thickness(3),
            Content = stack, BorderThickness = new Thickness(2), Tag = skin.Id, ToolTip = skin.Name };
        button.SizeChanged += (_, _) => stack.Width = Math.Max(5, button.ActualWidth - 10);
        stack.Height = audio ? 177 : 144;
        System.Windows.Automation.AutomationProperties.SetName(button, (audio ? "Audio " : "Video ") + skin.Name);
        button.Click += (_, _) =>
        {
            if (audio) _audioTouched = true;
            else _videoTouched = true;
            // A video choice should never undo an audio choice for the empty player.
            Selection = audio ? Selection with { Audio = skin.Id, AudioHome = !_homeTouched || Selection.AudioHome }
                              : Selection with { Video = skin.Id };
            RefreshCards();
            _preview(Selection);
        };
        _cards.Add((audio, skin, button, check));
        (audio ? Music : Videos).Children.Add(button);
    }

    private void HomeChecked(object sender, RoutedEventArgs e)
    {
        // Keyboard navigation and accessibility tools can check a radio without a click.
        if ((sender == AudioHomeButton) != Selection.AudioHome) ChooseHome(sender, e);
    }

    private void ChooseHome(object sender, RoutedEventArgs e)
    {
        _homeTouched = true;
        if ((sender == AudioHomeButton) == Selection.AudioHome) return;
        Selection = Selection with { AudioHome = sender == AudioHomeButton };
        RefreshCards();
        _preview(Selection);
    }

    private void RefreshCards()
    {
        foreach (var (music, skin, button, check) in _cards)
        {
            bool selected = Selection.Resolve(music) == skin;
            button.BorderBrush = (Brush)FindResource(selected ? "Accent" : "Line");
            button.Background = PlayerSkin.Paint(selected ? "#18383E" : "#172337");
            check.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
        AudioHomeButton.IsChecked = Selection.AudioHome;
        VideoHomeButton.IsChecked = !Selection.AudioHome;
        string home = Selection.Resolve(null).Name;
        Summary.Text = home;
        SkinHint.Text = _playingAudio switch
        {
            true => $"Playing music with {Selection.Resolve(true).Name}. When playback stops, CC Player will show {home}.",
            false => $"Playing video with {Selection.Resolve(false).Name}. When playback stops, CC Player will show {home}.",
            _ => $"CC Player will show {home} after saving and at startup. Playback uses the skin for each file type."
        };
    }

    private void Group(string label, IReadOnlyList<string> names, HashSet<string> defaults)
    {
        int selected = names.Count(defaults.Contains);
        Types.Children.Add(new TextBlock { Text = $"{label}    {selected} / {names.Count}", FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0,10,0,3) });
        var row = new WrapPanel();
        foreach (string ext in names)
        {
            bool active = defaults.Contains(ext);
            row.Children.Add(new TextBlock { Text = (active ? "\u2713 " : "") + ext, FontSize = 13,
                Foreground = (Brush)FindResource(active ? "Accent" : "Muted"), Margin = new Thickness(0,0,10,1) });
        }
        Types.Children.Add(row);
    }

    private int _refresh;
    private async void RegistrationStatus()
    {
        int request = ++_refresh;
        bool installed = FileAssociations.Registered();
        Registration.Text = installed ? "Checking your Windows defaults..." : "Run Setup.exe to register CC Player before choosing it in Windows.";
        var defaults = installed ? await System.Threading.Tasks.Task.Run(FileAssociations.CurrentDefaults) : new HashSet<string>();
        if (Dispatcher.HasShutdownStarted) return;
        void Finish() { if (request == _refresh) ShowFormatsStatus(installed, defaults); }
        if (Dispatcher.CheckAccess()) Finish();
        else _ = Dispatcher.InvokeAsync(Finish);
    }

    internal void ShowFormatsStatus(bool installed, HashSet<string> defaults)
    {
        Types.Children.Clear();
        Group("Audio", MediaFiles.AudioExtensions, defaults);
        Group("Video", MediaFiles.VideoExtensions, defaults);
        Group("Playlists", MediaFiles.PlaylistExtensions, defaults);
        int total = MediaFiles.AudioExtensions.Count + MediaFiles.VideoExtensions.Count + MediaFiles.PlaylistExtensions.Count;
        if (installed) Registration.Text = $"CC Player is registered. Windows uses it for {defaults.Count} of {total} file types. A check marks each default.";
    }
    private void Tab(bool formats)
    {
        IdlePicker.Visibility = formats ? Visibility.Collapsed : Visibility.Visible;
        SkinsPage.Visibility = formats ? Visibility.Collapsed : Visibility.Visible;
        FormatsPage.Visibility = formats ? Visibility.Visible : Visibility.Collapsed;
        SkinsTab.Background = formats ? Brushes.Transparent : PlayerSkin.Paint("#263C50");
        FormatsTab.Background = !formats ? Brushes.Transparent : PlayerSkin.Paint("#263C50");
        if (formats)
        {
            RegistrationStatus();
            Summary.Text = "Windows saves your file choices separately from skins.";
        }
        else RefreshCards();
        bool associationsOnly = formats && Selection == _initial;
        SaveButton.Visibility = associationsOnly ? Visibility.Collapsed : Visibility.Visible;
        Dismiss.Content = MainWindow.T(associationsOnly ? "Close" : "Cancel");
    }
    private void ShowSkins(object sender, RoutedEventArgs e) => Tab(false);
    private void ShowFormats(object sender, RoutedEventArgs e) => Tab(true);
    private void Apply(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_profilePath != null)
                Selection = Selection.Commit(_profilePath, _initial, _videoTouched, _audioTouched, _homeTouched);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException
            or System.Security.SecurityException or WaitHandleCannotBeOpenedException)
        {
            SaveError.Text = "Could not save skins. Check write access and click Save skins to retry. " + ex.Message;
            SaveError.Visibility = Visibility.Visible;
        }
    }
    private void OpenDefaults(object sender, RoutedEventArgs e)
    {
        if (!FileAssociations.OpenDefaults())
            Registration.Text = "Open Windows Settings, select Apps, then choose Default apps.";
    }
}
