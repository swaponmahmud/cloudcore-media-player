using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<MediaItem> _items = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private PlaybackEngine? _engine;
    private PlaybackHistory? _history;
    private int _index = -1, _repeat, _audioDelay, _subDelay, _buffer = 1000;
    private long _resume, _lastSave, _lastMove, _noticeUntil;
    private bool _active, _loaded, _shuffle, _mute, _hardware = true, _fullscreen, _listWasOpen, _drag;
    private float _speed = 1;
    private bool? _pausedIcon;
    private MediaItem? Current => _index >= 0 && _index < _items.Count ? _items[_index] : null;
    private Brush Accent => (Brush)FindResource("Accent");
    private Brush Muted => (Brush)FindResource("Muted");

    private readonly bool _testing;
    public MainWindow() : this(false) { }
    internal MainWindow(bool testing, string? profilePath = null)
    {
        _testing = testing;
        _prefs = testing || App.IsVerification ? new() : PlayerData.Load();
        _hardware = _prefs.Decoder != "none";
        _profilePath = testing ? profilePath : App.IsVerification ? null : SkinPreferences.Location;
        InitializeComponent();
        // Slider handles move-to-point presses before a normal XAML handler can see them.
        Timeline.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(SeekBegin), handledEventsToo: true);
        SourceInitialized += InitializeDisplay;
        LoadSkins();
        Queue.ItemsSource = _items;
        _items.CollectionChanged += (_, _) =>
        {
            _deckItems = null;
            ListLabel.Text = T("Playlist") + (_items.Count == 0 ? "" : $" ({_items.Count})");
            EmptyList.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        _clock.Tick += Tick;
        Stage.MouseLeftButtonUp += StageRelease;
        Stage.MouseMove += DragPicture;
        Stage.LostMouseCapture += (_,e) => { if (e.OriginalSource == Stage) CancelClick(); };
        Stage.MouseLeave += (_,_) => { if (_clickStart != null && !Stage.IsMouseCaptured) CancelClick(); };
        _clickTimer.Tick += CommitClick;
        Deactivated += (_,_) => CancelClick();
    }

    private void Ready(object sender, RoutedEventArgs e)
    {
        if (App.IsVerification) return;
        try
        {
            _engine = new PlaybackEngine(Surface.Handle, _testing, extraOptions: SubtitleOptions());
            ConfigureSound(_engine);
            SyncVolume();
        }
        catch (Exception ex)
        {
            if (_testing) throw;
            MessageBox.Show(this, $"Could not load the bundled video engine. Please reinstall CC Player.\n{ex.GetBaseException().Message}",
                Title, MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
            return;
        }
        try
        {
            _history = new PlaybackHistory(_testing ? ":memory:" : Path.Combine(PlayerData.Root, "history.db"));
        }
        catch { Notice("Resume history is unavailable. Playback still works."); }
        AudioToolsReady();
        VideoToolsReady();
        TvToolsReady();
        LookReady();
        RestorePreferences();
        if (!_testing) { NetworkReady(); ComponentsReady(); }
        _clock.Start();
    }

    internal void OpenLaunch(PlayerLaunch request, bool initial = false)
    {
        if (!initial)
        {
            RestoreFromTray();
            if (WindowState == WindowState.Minimized) WindowState = _beforeMinimize;
            if (!_testing)
            {
                var target = OwnedWindows.OfType<Window>().LastOrDefault(w => w.IsVisible) ?? this;
                target.Activate();
            }
        }
        if (request.Inputs.Length != 0)
            Import(request.Inputs, true, request.WorkingDirectory);
        else if (request.ChooseSkin && !_editingSkins)
            Dispatcher.InvokeAsync(() => PreferencesDialog(false));
        else if (initial) RecoverSession();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        CancelClick();
        CancelLyrics();
        CancelCover();
        CancelSeek();
        _clock.Stop();
        if (_fullscreen) FullscreenDisplay.Mark(new System.Windows.Interop.WindowInteropHelper(this).Handle, false);
        SavePosition();
        SaveSession();
        EndSession();
        ComponentsClosing();
        MultiVideoClosing();
        NetworkClosing();
        LookClosing();
        CloseUtilities();
        VideoToolsClosing();
        AudioToolsClosing();
        TvToolsClosing();
        _engine?.Dispose();
        _history?.Dispose();
    }

    private void SavePosition(bool finished = false)
    {
        if (_prefs.PrivateMode || !_prefs.KeepHistory || !_active || _history == null || _engine == null || Current is not { IsLocal: true } item) return;
        long time = _engine.Time, length = _engine.Length;
        if (!finished && (!_loaded || time < 2000 || length < 20000)) return;
        try { _history.SavePosition(item.Source, finished || time + 5000 >= length ? 0 : time); }
        catch { Notice("Could not save the playback position."); }
    }

    internal void Import(string[] sources, bool play, string? workingDirectory = null)
    {
        var entries = MediaFiles.Expand(sources, workingDirectory);
        if (entries.Count == 0) { Notice("No playable files or supported stream links found."); return; }
        int start = _items.Count;
        _folderSource = sources.Length == 1 && entries.Count == 1 && play &&
            !MediaFiles.IsPlaylist(sources[0]) && entries[0].IsLocal && !entries[0].IsAudio ? entries[0].Source : null;
        if (_prefs.QueueFolder && !_prefs.PrivateMode && _folderSource != null &&
            !Directory.Exists(sources[0]) && QueueVideos(_folderSource)) return;
        foreach (var entry in entries) _items.Add(entry);
        if (play || start == 0) Start(start);
        if (entries.Count > 1 && !_fullscreen && IsModern) SetList(true);
    }

    private void Start(int index)
    {
        if (_engine == null || index < 0 || index >= _items.Count) return;
        CancelClick();
        CancelLyrics();
        CancelCover();
        CancelSeek();
        SavePosition();
        _index = index;
        _info = ("-- kHz", "-- Kbps");
        var item = _items[index];
        if (_fullscreen && _music == false && item.IsAudio) ToggleFull();
        _loaded = _active = false;
        _audioDelay = _subDelay = 0;
        _resume = 0;
        try { _resume = !_prefs.PrivateMode && _prefs.KeepHistory ? _history?.Position(item.Source) ?? 0 : 0; }
        catch { Notice("Could not read the saved position."); }
        _lastSave = Environment.TickCount64;
        Queue.SelectedIndex = index;
        Queue.ScrollIntoView(item);
        Timeline.Value = 0;
        Timeline.IsEnabled = false;
        NowTitle.Text = AudioTitle.Text = item.Title;
        AudioDetails.Text = item.Kind + "   ·   Opening…";
        _music = item.IsAudio;
        Elapsed.Text = "00:00";
        RefreshSkin();
        Backdrop.Visibility = Visibility.Visible;
        Surface.Visibility = Visibility.Hidden;
        Notice("");
        VideoToolsStarting(item);
        TvToolsStarting(item);
        ResetSubtitles();
        _engine.Decoder = _prefs.Decoder;
        _skipIntro = true;
        _panning = false;
        _engine.TrackOptions = SubtitleOptions();
        if (!PlayWithAudioTransition(item)) { Failed(); return; }
        _active = true;
        AudioToolsStarting(item);
        SyncVolume();
        _engine.Rate(_speed);
        SetPlayIcon(true);
    }

    private void Tick(object? sender, EventArgs e)
    {
        long now = Environment.TickCount64;
        VideoToolsTick();
        AudioToolsTick();
        TvToolsTick();
        NetworkTick();
        LookTick();
        SubtitleTick();
        if (_profilePath != null && now >= _nextSkinCheck)
        {
            _nextSkinCheck = now + 1000;
            ReloadSkins();
        }
        if (now > _noticeUntil && Status.Visibility == Visibility.Visible) { Status.Visibility = Visibility.Collapsed; UpdateDeck(); }
        if (_fullscreen && _music != true && _engine?.HasVideo == true && now - _lastMove > 2700 &&
            !Controls.IsMouseOver && !MovieTransport.IsMouseOver && !_drag && IsActive && Status.Visibility != Visibility.Visible)
            Controls.Visibility = MovieTransport.Visibility = Visibility.Collapsed;
        if (!_active || _engine == null || Current is not { } item) return;
        var state = _engine.State;
        if (TvReconnect(state)) return;
        if (state == PlaybackState.Error) { Failed(); return; }
        if (state == PlaybackState.Ended || SkipCredits(item, state))
        {
            SavePosition(true);
            _active = false;
            if (_repeat == 2) Start(_index);
            else if (_index < _items.Count - 1 || _repeat == 1 || _shuffle && _items.Count > 1) Move(1);
            else if (!NextInFolder()) StopPlayback();
            return;
        }
        if (state is not (PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Buffering)) return;
        var len = _engine.Length;
        if (state == PlaybackState.Playing && !_loaded)
        {
            _loaded = true;
            RememberRecent(item);
            Checkpoint();
            _info = _engine.AudioInfo();
            if (_prefs.OnlineLyrics) RequestLyrics(false);
            RequestCover();
            SyncVolume();
            _engine.Rate(_speed);
        }
        if (_resume > 0 && _engine.Seekable)
        {
            if (_resume < len - 5000) _engine.Seek(_resume);
            _resume = 0;
        }
        else SkipOpening(item);
        // Album artwork can create a video output for an audio-only file.
        bool video = _engine.HasVideo && !item.IsMusicOnly;
        Surface.Visibility = video ? Visibility.Visible : Visibility.Hidden;
        Backdrop.Visibility = video ? Visibility.Hidden : Visibility.Visible;
        if (!video)
        {
            if (IsModern) Controls.Visibility = Visibility.Visible;
            AudioDetails.Text = $"{item.Kind}   ·   {state}";
        }
        bool audioOnly = !video && (item.IsAudio || _engine.Time > 800 && (_music == true || _engine.Tracks(true).Count > 0));
        if (_music != audioOnly) { _music = audioOnly; RefreshSkin(); }
        SetPlayIcon(state != PlaybackState.Paused);
        Timeline.IsEnabled = _engine.Seekable;
        if (!_drag)
        {
            Timeline.Maximum = Math.Max(1, len);
            Timeline.Value = _engine.Time;
            Elapsed.Text = Clock(_engine.Time);
        }
        Duration.Text = len > 0 ? Clock(len) : "LIVE";
        UpdateDeck();
        if (now - _lastSave >= 10000) { SavePosition(); Checkpoint(); _lastSave = now; }
    }

    private void SetPlayIcon(bool playing)
    {
        if (_pausedIcon == playing) return;
        _pausedIcon = playing;
        PlayGlyph.Data = Geometry.Parse(playing ? "M0,0H5V18H0Z M10,0H15V18H10Z" : "M1,0 L16,10 L1,20 Z");
        PlayGlyph.Margin = new Thickness(playing ? 0 : 3, 0, 0, 0);
    }

    private void StopPlayback()
    {
        CancelClick();
        CancelLyrics();
        CancelCover();
        CancelSeek();
        SavePosition();
        _active = _loaded = false;
        EndSession();
        _engine?.Stop();
        VideoToolsStopped();
        AudioToolsStopped();
        TvToolsStopped();
        ResetSubtitles();
        _index = -1;
        if (_fullscreen) ToggleFull();
        SetPlayIcon(false);
        _music = null;
        RefreshSkin();
        Backdrop.Visibility = Visibility.Visible;
        Surface.Visibility = Visibility.Hidden;
        AudioCard.Visibility = Visibility.Collapsed;
        NowTitle.Text = "";
        Timeline.IsEnabled = false;
        Timeline.Value = 0;
        Elapsed.Text = Duration.Text = "00:00";
        UpdateDeck();
    }

    private void Failed()
    {
        if (TvReconnect(PlaybackState.Error)) return;
        StopPlayback();
        Notice("Could not play the media. Check the file, stream address or network connection.", 7500);
    }

    private void Notice(string message, int ms = 4200)
    {
        Status.Text = message;
        Status.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _noticeUntil = Environment.TickCount64 + ms;
        Reveal();
        UpdateDeck();
    }

    private void PlayPause(object? sender, RoutedEventArgs e)
    {
        if (_items.Count == 0) OpenFiles(sender, e);
        else if (!_active) Start(Math.Max(0, Queue.SelectedIndex));
        else if (_engine != null) _engine.Pause(_engine.State != PlaybackState.Paused);
    }

    private void Move(int step)
    {
        int n = _items.Count;
        if (n == 0) return;
        if (step > 0 && _index == n - 1 && !_shuffle && _repeat == 0 && NextInFolder()) return;
        int next = _index < 0 ? 0 : (_index + step + n) % n;
        if (_shuffle && n > 1 && _index >= 0) next = (_index + Random.Shared.Next(1, n)) % n;
        Start(next);
    }

    private void Next(object? sender, RoutedEventArgs e) => Move(1);
    private void Previous(object? sender, RoutedEventArgs e) => Move(-1);
    private void Shuffle(object sender, RoutedEventArgs e)
    {
        _shuffle = !_shuffle;
        UpdateModes();
        ShuffleButton.ToolTip = _shuffle ? "Shuffle on" : "Shuffle off";
    }
    private void Repeat(object sender, RoutedEventArgs e)
    {
        _repeat = (_repeat + 1) % 3;
        UpdateModes();
        RepeatButton.Content = _repeat == 2 ? "\uE8ED" : "\uE8EE";
        RepeatButton.ToolTip = _repeat switch { 1 => "Repeat all", 2 => "Repeat one", _ => "Repeat off" };
    }

    private void OpenFiles(object? sender, RoutedEventArgs e) => ChooseFiles(true);
    private void AddFiles(object? sender, RoutedEventArgs e) => ChooseFiles(false);
    private void ChooseFiles(bool play)
    {
        var dialog = new OpenFileDialog { Filter = MediaFiles.Filter, Multiselect = true, AddToRecent = !_prefs.PrivateMode, Title = play ? "Open media" : "Add to playlist" };
        if (dialog.ShowDialog(this) == true) Import(dialog.FileNames, play);
    }
    private void AddFolder(object? sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Add media folder" };
        if (dialog.ShowDialog(this) == true) Import([dialog.FolderName], false);
    }
    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            if (paths.Length == 1 && Path.GetExtension(paths[0]).ToLowerInvariant() is ".srt" or ".vtt" or ".ass" or ".ssa")
                AttachTrack(paths[0], false);
            else Import(paths, !Playlist.IsMouseOver);
        }
    }
    private void SetList(bool show)
    {
        Playlist.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ArrangePlaylist();
        ListButton.Foreground = show ? PlayFace.Background : _displayedTheme is { } palette ? CustomTheme.TextOn(palette.Chrome) : (Brush)FindResource("Ink");
        if (show && Current != null) Queue.ScrollIntoView(Current);
    }
    private void ToggleList(object? sender, RoutedEventArgs e) => SetList(Playlist.Visibility != Visibility.Visible);
    private void SaveList(object sender, RoutedEventArgs e)
    {
        if (_items.Count == 0) { Notice("Add media before saving a playlist."); return; }
        if (_prefs.PrivateMode) { Notice("Playlist export is disabled in private mode."); return; }
        var d = new SaveFileDialog { Title = "Save playlist", DefaultExt = ".m3u8", Filter = "UTF-8 playlist|*.m3u8", FileName = "Playlist.m3u8" };
        if (_items.Any(item => !item.IsLocal)) d.Title = "Save playlist including full stream URLs";
        if (d.ShowDialog(this) == true)
        {
            try { MediaFiles.Save(d.FileName, _items); Notice("Playlist saved."); }
            catch (Exception ex) { Notice("Unable to save playlist. " + ex.Message); }
        }
    }
    private void QueuePlay(object sender, MouseButtonEventArgs e) => Start(Queue.SelectedIndex);
    private void QueueKeys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Start(Queue.SelectedIndex);
        else if (e.Key == Key.Delete) RemoveItem(sender, e);
        else return;
        e.Handled = true;
    }
    private void RemoveItem(object sender, RoutedEventArgs e)
    {
        int selected = Queue.SelectedIndex;
        if (selected < 0) return;
        bool playing = _index == selected;
        if (playing) StopPlayback();
        else if (selected < _index) --_index;
        _items.RemoveAt(selected);
        if (_items.Count == 0) RefreshSkin();
        else if (playing) Start(Math.Min(selected, _items.Count - 1));
    }
    private void ClearList(object sender, RoutedEventArgs e) { StopPlayback(); _items.Clear(); RefreshSkin(); }
}
