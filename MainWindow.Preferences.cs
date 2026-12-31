using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private readonly PlayerData _prefs;
    private string? _folderSource;
    private Forms.NotifyIcon? _trayIcon;
    private readonly CancellationTokenSource _lifetime = new();
    private static bool _bangla;
    internal static bool InBangla => _bangla;
    internal static string T(string key) => _bangla ? BanglaUi.Text(key) : key;

    private void RestorePreferences()
    {
        if (_testing) return;
        ApplyLanguage();
        if (_prefs.KeepVolume)
        {
            Volume.Value = _prefs.Volume;
            _mute = _prefs.Mute;
            SyncVolume();
        }
        if (!_prefs.PrivateMode && _prefs.KeepQueue && _prefs.Queue.Count > 0)
        {
            // Avoid probing thousands of files on startup. Validate the selected source on play.
            foreach (var path in _prefs.Queue) _items.Add(new MediaItem(path,Path.GetFileNameWithoutExtension(path)));
            var selected = _items.FirstOrDefault(i=>i.Source == _prefs.LastSelection);
            if (selected != null) Queue.SelectedItem = selected;
            RefreshSkin();
        }
        if (_prefs.UpdateAlerts) _ = CheckOnStartup();
    }
    private void SaveSession()
    {
        if (_testing || App.IsVerification) return;
        _prefs.Volume = _prefs.KeepVolume ? (int)Math.Round(Volume.Value) : 75;
        _prefs.Mute = _prefs.KeepVolume && _mute;
        _prefs.Capture(_items,Current ?? Queue.SelectedItem as MediaItem);
        if (!_prefs.Save() && IsVisible) Notice("Could not save the player profile.");
    }
    private void RememberRecent(MediaItem item)
    {
        if (_prefs.PrivateMode || !_prefs.KeepHistory || !PlayerData.Local(item.Source)) return;
        if (item.IsAudio) Listening.Record(_prefs.Plays,item.Source);
        _prefs.Recent.RemoveAll(s=>s.Equals(item.Source,StringComparison.OrdinalIgnoreCase));
        _prefs.Recent.Insert(0,item.Source);
        if (_prefs.Recent.Count > 100) _prefs.Recent.RemoveAt(100);
    }
    private bool NextInFolder()
    {
        if (!_prefs.AutoNext || _folderSource == null || _folderSource != Current?.Source ||
            PlayerData.NextVideo(_folderSource) is not { } next) return false;
        _folderSource = next;
        _items.Add(new MediaItem(next, Path.GetFileNameWithoutExtension(next)));
        Start(_items.Count-1);
        return true;
    }
    private void ApplyLanguage()
    {
        _bangla = _prefs.Bangla;
        WelcomeHint.Text = T("Drop video, audio or a playlist here");
        SettingsText.Text = T("Settings");
        ToolsButton.Content = T("Tools");
        InfoButton.Content = T("About");
        OpenText.Text = T("Open files");
        TopText.Text = T("Open");
        StreamText.Text = T("Open stream");
        ListLabel.Text = T("Playlist") + (_items.Count == 0 ? "" : $" ({_items.Count})");
        BanglaUi.Apply(this, _bangla);
    }

    internal void EditPreferences(Window owner, int page = 0)
    {
        var prefs = new PreferencesWindow(_prefs,page){Owner=owner};
        if (prefs.ShowDialog()!=true) return;
        if (!_prefs.KeepHistory)
        {
            try { _history?.Clear(); } catch { Notice("Unable to clear resume positions."); }
            _prefs.Plays.Clear();
            EndSession();
            _prefs.Recent.Clear();
            _resume=0;
        }
        ApplyLanguage();
        if (owner!=this) BanglaUi.Apply(owner,_bangla);
        if (!_prefs.UpdateAlerts) { _prefs.AutoDownload=false; ClearDownload(); }
        SaveSession();
        RefreshCaptions();
        if (_prefs.UpdateAlerts && !_testing) _ = CheckOnStartup();
    }

    private void ShowRecent()
    {
        var win = new Window { Owner=this, Title=T("Recent files"), Style=(Style)FindResource("BaseWindow"),
            WindowStartupLocation=WindowStartupLocation.CenterOwner, Width=630, Height=470, ShowInTaskbar=false };
        var pane=new DockPanel{Margin=new Thickness(20)};
        var rows=new ListBox {Background=PlayerSkin.Paint("#17263B"),Foreground=(Brush)FindResource("Ink"),
            BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        ScrollViewer.SetHorizontalScrollBarVisibility(rows,ScrollBarVisibility.Disabled);
        var bottom=new DockPanel{Margin=new Thickness(0,14,0,0)};
        DockPanel.SetDock(bottom,Dock.Bottom);
        var play=new Button{Content=T("Play"),Style=(Style)FindResource("Action"),IsDefault=true};
        var clear=new Button{Content=T("Clear history"),HorizontalAlignment=HorizontalAlignment.Left};
        DockPanel.SetDock(play,Dock.Right);
        bottom.Children.Add(play);
        bottom.Children.Add(clear);
        pane.Children.Add(bottom);
        pane.Children.Add(rows);
        foreach (var path in _prefs.Recent)
        {
            var line=new StackPanel{Margin=new Thickness(8,5,8,5)};
            line.Children.Add(new TextBlock{Text=Path.GetFileName(path), FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
            line.Children.Add(new TextBlock{Text=path, FontSize=12, Foreground=Muted, TextTrimming=TextTrimming.CharacterEllipsis});
            rows.Items.Add(new ListBoxItem {Content=line,Tag=path,ToolTip=path});
        }
        void Empty()
        {
            rows.Items.Add(new ListBoxItem{Content=T("No recent files"), IsEnabled=false});
            play.IsEnabled=clear.IsEnabled=false;
        }
        if (rows.Items.Count == 0) Empty(); else rows.SelectedIndex=0;
        clear.Click+=(_,_)=>{
            _prefs.Recent.Clear(); _prefs.Plays.Clear(); rows.Items.Clear(); Empty(); SaveSession();
        };
        void Pick()
        {
            if (rows.SelectedItem is not ListBoxItem {Tag:string path}) return;
            win.Close();
            Import([path],true);
        }
        play.Click+=(_,_)=>Pick();
        rows.MouseDoubleClick+=(_,_)=>Pick();
        win.Content=pane;
        win.ShowDialog();
    }

    internal void AddFeatureMenus(ContextMenu menu)
    {
        void Group(string name,Action<ContextMenu> fill)
        {
            var buffer = new ContextMenu();
            fill(buffer);
            var header=new MenuItem {Header=T(name)};
            while (buffer.Items.Count!=0)
            {
                var entry=buffer.Items[0];
                buffer.Items.RemoveAt(0);
                header.Items.Add(entry);
            }
            if (header.HasItems) menu.Items.Add(header);
        }
        Add(menu,"Media Center…",OpenMediaCenter);
        Add(menu,"Component Manager…",ShowComponents);
        Add(menu,"Playback controls…",PlaybackSettings);
        Add(menu,"Go to time…    Ctrl+G",GoToTime);
        if (!_prefs.PrivateMode)
        {
            Add(menu,"Continue watching…",()=>ShowGallery(false));
            Add(menu,"Recent files…",ShowRecent);
        }
        Line(menu);
        Group("Video tools",AddVideoTools);
        Group("Music tools",AddAudioTools);
        Group("Live TV",AddTvTools);
        Group("Subtitle tools",AddSubtitleTools);
        Group("Media studio",AddStudioTools);
        Group("Network & devices",AddNetworkTools);
        Group("Appearance",AddLookTools);
        Group("System & privacy",AddSystemTools);
        Add(menu,"Preferences…",()=>EditPreferences(this));
    }

    private string KeyChord(KeyEventArgs e) =>
        PreferencesWindow.BindingName(e.Key == Key.System ? e.SystemKey : e.Key,Keyboard.Modifiers);
    private bool IsReassigned(KeyEventArgs e) => _prefs.Keys.Count > 0 && PreferencesWindow.Defaults.Any(p =>
        p.Value == KeyChord(e) && _prefs.Keys.GetValueOrDefault(p.Key,p.Value) != p.Value);
    private bool HandleShortcut(KeyEventArgs e)
    {
        if (_prefs.Keys.Count==0 || Queue.IsKeyboardFocusWithin && e.Key is Key.Up or Key.Down or Key.Enter or Key.Delete) return false;
        string chord=KeyChord(e);
        var mapping=_prefs.Keys.FirstOrDefault(k=>k.Value==chord);
        if (mapping.Key==null || PreferencesWindow.Defaults.GetValueOrDefault(mapping.Key)==chord) return false;
        switch (mapping.Key)
        {
            case "Play / pause": PlayPause(this,e); break;
            case "Stop": StopPlayback(); break;
            case "Mute": Mute(this,e); break;
            case "Full screen": if (!e.IsRepeat) ToggleFull(); break;
            case "Next": Next(this,e); break;
            case "Previous": Previous(this,e); break;
            case "Seek forward": case "Seek back":
                if (_active && _engine != null) UserSeek(_engine.Time+(mapping.Key=="Seek forward"?10000:-10000)); break;
            case "Volume up": case "Volume down": Volume.Value+=mapping.Key=="Volume up"?5:-5; break;
            case "Open files": ChooseFiles(true); break;
            case "Playlist": ToggleList(this,e); break;
            case "Subtitles": ChooseTrack(false); break;
            case "Snapshot": Snapshot(); break;
            case "Open stream": OpenStream(this,e); break;
            default:return false;
        }
        e.Handled=true; Reveal(); return true;
    }

    private void TrayStateChanged()
    {
        if (_testing || App.IsVerification || _prefs is null || !_prefs.Tray || _mini!=null ||
            WindowState!=WindowState.Minimized || !IsLoaded) return;
        try
        {
            if (_trayIcon==null)
            {
                _trayIcon = new Forms.NotifyIcon {Text="CC Player",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application};
                _trayIcon.DoubleClick+=(_,_)=>RestoreFromTray();
                var commands = new Forms.ContextMenuStrip();
                commands.Items.Add(T("Restore"),null,(_,_)=>RestoreFromTray());
                commands.Items.Add(T("Play / pause"),null,(_,_)=>PlayPause(this,new RoutedEventArgs()));
                commands.Items.Add(T("Exit"),null,(_,_)=>Close());
                _trayIcon.ContextMenuStrip=commands;
            }
            _trayIcon.Visible=true;
            Hide();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException)
        { Notice("Could not minimize to the system tray."); }
    }
    private void RestoreFromTray()
    {
        if (_trayIcon?.Visible != true) return;
        _trayIcon.Visible=false;
        Show();
        WindowState=_beforeMinimize;
        Activate();
    }

    private async Task CheckOnStartup()
    {
        if (DateTime.UtcNow-_prefs.LastChecked < TimeSpan.FromDays(1)) return;
        _prefs.LastChecked=DateTime.UtcNow;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        try
        {
            var next=await GitHubUpdates.Shared.CheckAsync(typeof(MainWindow).Assembly.GetName().Version!,_prefs.PreviewUpdates,timeout.Token);
            if (next==null || timeout.IsCancellationRequested || !_prefs.UpdateAlerts) return;
            if (_prefs.AutoDownload && !PlayerData.Portable && await StageUpdate(next)) return;
            InfoButton.Content=T("Update available");
            Notice($"CC Player {next.Version} is available. Open About to update.",12000);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Net.Http.HttpRequestException or OperationCanceledException or TimeoutException) { }
    }
    private void CloseUtilities()
    {
        _lifetime.Cancel();
        _prepared?.Dispose();
        _trayIcon?.ContextMenuStrip?.Dispose();
        _trayIcon?.Dispose();
        ResetSubtitles();
    }
}
