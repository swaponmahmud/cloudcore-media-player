using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class PreferencesWindow : Window
{
    internal static readonly Dictionary<string, string> Defaults = new()
    {
        ["Play / pause"]="Space", ["Stop"]="S", ["Mute"]="M", ["Full screen"]="F",
        ["Next"]="PageDown", ["Previous"]="PageUp", ["Seek forward"]="Right", ["Seek back"]="Left",
        ["Volume up"]="Up", ["Volume down"]="Down", ["Open files"]="Ctrl+O", ["Playlist"]="Ctrl+L",
        ["Subtitles"]="Ctrl+T", ["Snapshot"]="Ctrl+S", ["Open stream"]="Ctrl+U"
    };
    private readonly PlayerData _prefs;
    private readonly Dictionary<string,string> _keys;
    internal static readonly string[] Languages = ["", "bn", "en", "hi", "ur", "ar", "es", "fr", "ja", "ko", "zh", "de"];
    private static readonly string[] LanguageLabels = ["Automatic", "বাংলা", "English", "Hindi", "Urdu", "Arabic", "Spanish", "French", "Japanese", "Korean", "Chinese", "German"];
    private static readonly string[] ColorsList = ["#FFFFFF", "#FFE563", "#83FFE4", "#B6E3FF", "#FFB487", "#FF91BA"];
    internal PreferencesWindow(PlayerData prefs, int page)
    {
        InitializeComponent();
        _prefs = prefs;
        LanguageBox.SelectedIndex = prefs.Bangla ? 1 : 0;
        AutoNext.IsChecked = prefs.AutoNext;
        RestoreList.IsChecked = prefs.KeepQueue;
        RememberVolume.IsChecked = prefs.KeepVolume;
        Recent.IsChecked = prefs.KeepHistory;
        Tray.IsChecked = prefs.Tray;
        Alerts.IsChecked = prefs.UpdateAlerts;
        Preview.IsChecked = prefs.PreviewUpdates;
        Ffmpeg.Text = prefs.Ffmpeg;
        Model.Text = prefs.Model;
        Whisper.Text = prefs.Whisper;
        Translator.Text = prefs.TranslationServer;
        IndexUrl.Text = prefs.SubtitleServer;
        AudioLanguage.ItemsSource = SubtitleLanguage.ItemsSource = LanguageLabels;
        AudioLanguage.SelectedIndex = Math.Max(0, Array.IndexOf(Languages,prefs.AudioLanguage));
        SubtitleLanguage.SelectedIndex = Math.Max(0, Array.IndexOf(Languages,prefs.SubtitleLanguage));
        Charset.ItemsSource = new[] { "UTF-8", "UTF-16", "windows-1252", "windows-1256", "ISCII-Bengali", "shift_jis", "GB18030" };
        Charset.SelectedItem = prefs.SubtitleEncoding;
        if (Charset.SelectedIndex < 0) Charset.SelectedIndex = 0;
        Typeface.ItemsSource = Fonts.SystemFontFamilies.Select(f=>f.Source).Append("Nirmala UI").Distinct().Order().ToArray();
        Typeface.SelectedItem = prefs.SubtitleFont;
        if (Typeface.SelectedIndex < 0) Typeface.SelectedItem = "Nirmala UI";
        ColorChoice.ItemsSource = new[] { "White", "Yellow", "Mint", "Sky blue", "Orange", "Pink" };
        ColorChoice.SelectedIndex = Math.Max(0,Array.IndexOf(ColorsList,prefs.SubtitleColor));
        FontScale.Value = prefs.SubtitleSize;
        CaptionHeight.Value = prefs.SubtitleHeight;
        _keys = Defaults.ToDictionary(k=>k.Key,k=>prefs.Keys.GetValueOrDefault(k.Key,k.Value));
        RenderKeys();
        Sections.SelectedIndex = page;
        BanglaUi.Apply(this,prefs.Bangla);
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
        string name = (string)((Button)sender).Tag;
        var picker = new OpenFileDialog { Filter = name == "Model" ? "Whisper model|*.bin" : "Executable|*.exe" };
        if (picker.ShowDialog(this)==true) ((TextBox)FindName(name)).Text = picker.FileName;
    }

    private void SectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if (Pages == null) return;
        for (int i=0;i<Pages.Children.Count;i++)
            Pages.Children[i].Visibility = (i == Sections.SelectedIndex) ? Visibility.Visible : Visibility.Collapsed;
        PageScroll.ScrollToHome();
    }

    internal static string BindingName(Key key, ModifierKeys mods) =>
        (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
        (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (key == Key.PageDown ? "PageDown" : key == Key.PageUp ? "PageUp" : key.ToString());
    private void RenderKeys()
    {
        KeysPanel.Children.Clear();
        foreach (string name in Defaults.Keys)
        {
            var row = new DockPanel { Margin=new Thickness(0,3,0,3) };
            var button = new Button { Width=148, Height=32, Content=_keys[name], Style=(Style)FindResource("Secondary") };
            button.PreviewKeyDown += (_, e) =>
            {
                var k = e.Key == Key.System ? e.SystemKey : e.Key;
                if (k is Key.Tab or Key.Escape) return;
                e.Handled = true;
                if (k is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.None) return;
                string chord = BindingName(k, Keyboard.Modifiers);
                if (k is Key.F11 or Key.Enter or Key.Delete || chord is "Ctrl+OemComma" or "Alt+F4" || Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)
                    || _keys.Any(pair=>pair.Key != name && pair.Value==chord))
                { ErrorText.Text = "This shortcut is reserved or already in use."; return; }
                button.Content = _keys[name] = chord;
                ErrorText.Text="";
            };
            DockPanel.SetDock(button,Dock.Right);
            row.Children.Add(button);
            row.Children.Add(new TextBlock { Text=MainWindow.T(name),VerticalAlignment=VerticalAlignment.Center });
            KeysPanel.Children.Add(row);
        }
    }
    private void DefaultKeys(object sender,RoutedEventArgs e)
    {
        foreach (var pair in Defaults) _keys[pair.Key]=pair.Value;
        ErrorText.Text="";
        RenderKeys();
    }
    private void Save(object sender,RoutedEventArgs e)
    {
        try
        {
            foreach (var endpoint in new[] { Translator.Text,IndexUrl.Text })
                if (!string.IsNullOrWhiteSpace(endpoint)) CaptionServices.Endpoint(endpoint.Trim());
        }
        catch (System.IO.InvalidDataException)
        {
            Sections.SelectedIndex=3;
            ErrorText.Text="Enter an HTTPS or loopback URL without credentials, queries or fragments.";
            return;
        }
        _prefs.AutoNext=AutoNext.IsChecked==true;
        _prefs.Bangla=LanguageBox.SelectedIndex==1;
        _prefs.KeepHistory=Recent.IsChecked==true;
        _prefs.KeepQueue=RestoreList.IsChecked==true;
        _prefs.KeepVolume=RememberVolume.IsChecked==true;
        _prefs.Tray=Tray.IsChecked==true;
        _prefs.UpdateAlerts=Alerts.IsChecked==true;
        _prefs.PreviewUpdates=Preview.IsChecked==true;
        _prefs.Keys=_keys.Where(pair=>Defaults[pair.Key]!=pair.Value).ToDictionary();
        _prefs.SubtitleFont=(string)Typeface.SelectedItem;
        _prefs.SubtitleColor=ColorsList[ColorChoice.SelectedIndex];
        _prefs.SubtitleSize=(int)FontScale.Value;
        _prefs.SubtitleHeight=(int)CaptionHeight.Value;
        _prefs.SubtitleEncoding=(string)Charset.SelectedItem;
        _prefs.SubtitleLanguage=Languages[SubtitleLanguage.SelectedIndex];
        _prefs.AudioLanguage=Languages[AudioLanguage.SelectedIndex];
        _prefs.Whisper=Whisper.Text; _prefs.Ffmpeg=Ffmpeg.Text; _prefs.Model=Model.Text;
        _prefs.TranslationServer=Translator.Text.Trim(); _prefs.SubtitleServer=IndexUrl.Text.Trim();
        DialogResult=true;
    }
}
