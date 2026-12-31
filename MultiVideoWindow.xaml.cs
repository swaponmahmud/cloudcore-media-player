using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MultiVideoWindow : Window
{
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly MultiVideoPane[] _panes = new MultiVideoPane[4];
    private int _speaker = -1;
    private bool _muted, _ready, _closed;
    internal IReadOnlyList<MultiVideoPane> Panes => _panes;
    internal int Speaker => _muted ? -1 : _speaker;
    internal bool Released => _closed && !_clock.IsEnabled && _panes.All(p => p.Engine == null);

    internal MultiVideoWindow(bool testing, bool hardware, string decoder, int volume, bool mute)
    {
        InitializeComponent();
        for (int index = 0; index < _panes.Length; index++)
        {
            int slot = index;
            var pane = new MultiVideoPane(slot, testing, hardware, decoder, () => Choose(slot),
                () => SelectAudio(slot), () => Clear(slot));
            GridOfVideos.Children.Add(pane);
            _panes[index] = pane;
        }
        Volume.Value = Math.Clamp(volume, 0, 100);
        _muted = mute;
        _ready = true;
        RefreshAudio();
        _clock.Tick += Tick;
        Loaded += (_, _) => _clock.Start();
        Closing += (_, _) => Release();
        Closed += (_, _) => Release();
    }

    private void Release()
    {
        if (_closed) return;
        _closed = true;
        _clock.Stop();
        _clock.Tick -= Tick;
        foreach (var pane in _panes) pane.Dispose();
    }

    private void Tick(object? sender, EventArgs e)
    {
        if (_closed) return;
        foreach (var pane in _panes) pane.Refresh();
    }

    internal static bool IsVideo(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !MediaFiles.IsLocalPath(path) || path.Any(char.IsControl) ||
            !MediaFiles.VideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return false;
        try
        {
            var drive = new DriveInfo(path[..3]);
            return drive.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.CDRom or DriveType.Ram &&
                File.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
    }

    private void Choose(int? slot)
    {
        var dialog = new OpenFileDialog
        {
            Multiselect = slot == null,
            AddToRecent = false,
            Title = slot is int n ? $"Choose a video for pane {n + 1}" : "Choose up to four local videos",
            Filter = "Local videos|" + string.Join(";", MediaFiles.VideoExtensions.Select(extension => "*" + extension))
        };
        if (dialog.ShowDialog(this) == true) OpenVideos(dialog.FileNames, slot ?? 0);
    }

    private void ChooseFiles(object sender, RoutedEventArgs e) => Choose(null);

    private void CheckDrag(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void FilesDropped(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        int slot = Array.FindIndex(_panes, pane =>
            new Rect(pane.RenderSize).Contains(e.GetPosition(pane)));
        OpenVideos(paths, Math.Max(0, slot));
    }

    internal int OpenVideos(IEnumerable<string> paths, int first = 0, long position = 0, bool paused = false)
    {
        if (_closed || first is < 0 or > 3) return 0;
        int loaded = 0, ignored = 0;
        foreach (var path in paths)
        {
            if (loaded == 4) { ignored++; continue; }
            if (!IsVideo(path)) { ignored++; continue; }
            int slot = (first + loaded) % _panes.Length;
            if (_speaker < 0) _speaker = slot;
            _panes[slot].SetAudio(Speaker == slot, (int)Volume.Value);
            _panes[slot].Open(path, position, paused);
            loaded++;
        }
        RefreshAudio();
        Message.Text = loaded == 0 ? "Choose a local video file. Streams, network drives, audio and playlists are excluded." :
            ignored > 0 ? $"Opened {loaded} · Skipped {ignored} unsupported or extra files." :
            "Use 1–4 to choose the sound. Space pauses or resumes all videos.";
        return loaded;
    }

    internal void SelectAudio(int index)
    {
        if (_closed || index is < 0 or > 3 || !_panes[index].Occupied) return;
        _speaker = index;
        _muted = false;
        if (Volume.Value == 0) Volume.Value = 50;
        RefreshAudio();
    }

    private void RefreshAudio()
    {
        int count = _panes.Count(p => p.Occupied);
        if (_speaker < 0 || !_panes[_speaker].Occupied) _speaker = Array.FindIndex(_panes, p => p.Occupied);
        // Silence the old player before enabling another output.
        for (int i = 0; i < _panes.Length; ++i)
            if (i != Speaker) _panes[i].SetAudio(false, (int)Volume.Value);
        if (Speaker >= 0) _panes[Speaker].SetAudio(true, (int)Volume.Value);
        PlayAll.IsEnabled = PauseAll.IsEnabled = ClearAll.IsEnabled = count > 0;
        Count.Text = $"{count} / 4";
        Mute.Content = _muted ? "Unmute" : "Mute";
        Level.Text = $"{(int)Volume.Value}%";
    }

    private void AdjustVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _closed) return;
        _muted = false;
        RefreshAudio();
    }

    private void MuteClick(object sender, RoutedEventArgs e)
    {
        _muted = !_muted;
        RefreshAudio();
    }

    internal void Clear(int index)
    {
        if (_closed || index is < 0 or > 3) return;
        _panes[index].Clear();
        RefreshAudio();
    }

    internal void SetAllPaused(bool pause)
    {
        if (_closed) return;
        foreach (var pane in _panes) pane.SetPaused(pause);
    }

    private void PlayAllClick(object sender, RoutedEventArgs e) => SetAllPaused(false);
    private void PauseAllClick(object sender, RoutedEventArgs e) => SetAllPaused(true);
    private void ClearAllClick(object sender, RoutedEventArgs e)
    {
        foreach (var pane in _panes) pane.Clear();
        RefreshAudio();
        Message.Text = "Drop local videos into the grid or choose Open files.";
    }

    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key is >= Key.D1 and <= Key.D4) SelectAudio(e.Key - Key.D1);
        else if (e.Key is >= Key.NumPad1 and <= Key.NumPad4) SelectAudio(e.Key - Key.NumPad1);
        else if (e.Key == Key.Space)
        {
            if (!e.IsRepeat) SetAllPaused(_panes.Any(p => p.Engine?.State == PlaybackState.Playing));
        }
        else return;
        e.Handled = true;
    }
}
