using System.IO;
using System.Windows;
using System.Windows.Input;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestPreferences(string dir)
    {
        var folder=Directory.CreateDirectory(Path.Combine(dir,"sequence")).FullName;
        string Child(string name) => Path.Combine(folder,name);
        foreach (var leaf in new[]{"E2.mp4","E10.mkv","E1.webm","E3.mp3","E4.m3u","E6.srt"})
            File.WriteAllText(Child(leaf),"");
        Check(PlayerData.NextVideo(Child("E1.webm"))==Child("E2.mp4") &&
            PlayerData.NextVideo(Child("E2.mp4"))==Child("E10.mkv") &&
            PlayerData.NextVideo(Child("E10.mkv"))==null,"next video uses natural order and skips audio, subtitle and playlist");
        var local=new MediaItem(Child("E2.mp4"),"Episode");
        var remote=new MediaItem("https://example.invalid/video.mp4?token=private","Stream");
        var prefs=new PlayerData{Volume=146, Bangla=true, Recent=[local.Source], Keys=new(){["Mute"]="Ctrl+J"}};
        prefs.Capture([local,remote],remote);
        string path=Child("prefs.json");
        Check(prefs.Save(path) && !File.ReadAllText(path).Contains("private"),"stream addresses excluded from saved session");
        var loaded=PlayerData.Load(path);
        Check(loaded.Volume==146 && loaded.Bangla && loaded.Queue.SequenceEqual(new[]{local.Source}) &&
            loaded.LastSelection==null && loaded.Keys["Mute"]==PreferencesWindow.BindingName(Key.J,ModifierKeys.Control),
            "preserve volume, local queue, interface language and shortcut");
        prefs.KeepHistory=prefs.KeepQueue=false;
        prefs.Capture([local],local);
        Check(prefs.Queue.Count==0 && prefs.Recent.Count==0 && prefs.LastSelection==null,"opt out of queue and history");
        var theme=Child("colors.json");
        CustomTheme.Dusk.Save(theme);
        Check(CustomTheme.Load(theme)==CustomTheme.Dusk,"custom theme export and import");
        try { (CustomTheme.Dusk with {Glow="invalid"}).Save(theme); throw new Exception("Invalid color accepted."); }
        catch (InvalidDataException) { Check(CustomTheme.Load(theme)==CustomTheme.Dusk,"invalid theme preserves old export"); }
        var ui = new PreferencesWindow(loaded,0) { ShowInTaskbar=false,ShowActivated=false,Left=-5000,Top=-5000,
            WindowStartupLocation=WindowStartupLocation.Manual };
        try
        {
            ui.Show();
            Render(ui,"preferences-bn");
            Check((string)ui.AutoNext.Content==BanglaUi.Text("Play the next video in the same folder") &&
                ((string)ui.AutoNext.Content).StartsWith("একই"),"Bengali preferences render");
            BanglaUi.Apply(ui,false);
            Check((string)ui.AutoNext.Content=="Play the next video in the same folder","restore English labels");
        }
        finally { ui.Close(); }
    }

    private static void TestToolsMenu(MainWindow home)
    {
        var menu = new System.Windows.Controls.ContextMenu();
        home.AddFeatureMenus(menu);
        var groups = menu.Items.OfType<System.Windows.Controls.MenuItem>().Where(i=>i.HasItems).ToArray();
        Check(groups.Length==8 && groups.Select(i=>i.Header.ToString()).SequenceEqual(new[]{"Video tools","Music tools","Live TV","Subtitle tools","Media studio","Network & devices","Appearance","System & privacy"}), "Tools exposes interactive video, music, live TV and subtitle submenus");
        BanglaUi.Apply(home,true);
        Check(home.ToolsButton.Content.Equals("টুলস"), "main toolbar language change");
        BanglaUi.Apply(home,false);
        Check(home.ToolsButton.Content.Equals("Tools"), "return toolbar to English");
    }

    private static void TestSubtitles(string dir)
    {
        var path=Path.Combine(dir,"bangla.vtt");
        File.WriteAllText(path,"WEBVTT\n\n00:01.500 --> 00:02.050\n<b>বাংলা</b>\n\n00:03.000 --> 00:05.000\nSecond\nline\n");
        var rows=CaptionIO.Read(path,"UTF-8");
        Check(rows.Length==2 && CaptionIO.Current(rows,1499)=="" && CaptionIO.Current(rows,1500)=="বাংলা" &&
            CaptionIO.Current(rows,2050)=="" && CaptionIO.Current(rows,4000).Contains("line"),"WebVTT Unicode, markup and caption timing");
        Check(CaptionIO.Parse(CaptionIO.ToSrt(rows)).SequenceEqual(rows),"Bengali SRT export roundtrip");
        Check(!CaptionIO.Allowed("file:///C:/a.srt") && !CaptionIO.Allowed("http://example.org") &&
            !CaptionIO.Allowed("https://test:private@example.org"),"invalid subtitle download URLs blocked");
    }
}
