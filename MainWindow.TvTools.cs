using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private readonly TvLibrary _television = new();
    private TvWindow? _tvWindow;
    private TvChannel? _tvTuned;
    private PlaybackEngine.TvCapture? _tvCapture;
    private long _tvSampleAt, _tvStableSince, _tvRetryAt, _tvRecordingSince;
    private int _tvAttempts;
    private uint? _tvSample;
    private uint? _tvFrames;
    private string _tvStatus = "No channel playing";

    private void TvToolsReady()
    {
        if (!_testing && !App.IsVerification) _television.LoadFavourites(PlayerData.Root);
    }

    private void AddTvTools(ContextMenu menu)
    {
        Add(menu, "Channels and TV guide…", OpenTv);
        Add(menu, "AmaderFTP live TV…", OpenProviderTv);
        if (_tvTuned == null) return;
        Add(menu, "Previous channel    ←", () => TvKey(Key.Left));
        Add(menu, "Next channel    →", () => TvKey(Key.Right));
        Add(menu, _tvCapture == null ? "Record channel…" : "Stop recording", ToggleRecording);
        Add(menu, _tvStatus, () => Notice(_tvStatus));
    }

    private void OpenTv() => ShowTvGuide(false);

    private void ShowTvGuide(bool provider)
    {
        if (_tvWindow != null) { _tvWindow.Activate(); return; }
        var window = new TvWindow(_television, _tvTuned, ToggleRecording) { Owner = this, ProviderUrl = _providers.Television };
        if (provider) window.Loaded += async (_, _) => await window.LoadProvider();
        _tvWindow = window;
        window.SetStatus(_tvStatus, _tvTuned != null, _tvCapture != null);
        try
        {
            if (window.ShowDialog() == true && window.Selection is { } channel)
                PlayChannel(channel);
        }
        finally { _tvWindow = null; }
    }

    private void PlayChannel(TvChannel channel)
    {
        int index = _items.IndexOf(new MediaItem(channel.Address, channel.Name));
        if (index < 0)
        {
            index = _items.Count;
            _items.Add(new MediaItem(channel.Address, channel.Name));
        }
        Start(index);
    }

    private bool TvKey(Key key)
    {
        if (_tvTuned == null || key is not (Key.Left or Key.Right or Key.PageUp or Key.PageDown)) return false;
        var channels = _television.Lineup;
        if (channels.Count == 0) return false;
        int index = channels.FindIndex(c => c.Address == _tvTuned.Address);
        int step = key is Key.Left or Key.PageUp ? -1 : 1;
        PlayChannel(channels[index < 0 ? 0 : (index + step + channels.Count) % channels.Count]);
        return true;
    }

    private void TvToolsStarting(MediaItem item)
    {
        if (_tvTuned?.Address != item.Source) TvToolsStopped();
        _tvTuned ??= item.IsLocal ? null : _television.Channels.Find(c => c.Address == item.Source);
        _tvSampleAt = _tvRetryAt = _tvStableSince = 0;
        _tvSample = null;
        _tvFrames = null;
        if (_tvTuned != null) _tvStatus = _tvTuned.Name + "  ·  Connecting…";
    }

    private void TvToolsStopped()
    {
        if (_tvTuned != null) TvNetwork.Route(_tvTuned.Address, null);
        _onBackup = false;
        _tvTuned = null;
        _tvRetryAt = 0;
        _tvAttempts = 0;
        _tvStatus = "No channel playing";
        StopTvRecording();
        _tvWindow?.SetStatus(_tvStatus, false, false);
    }

    private void TvToolsClosing() => StopTvRecording(false);

    // Scope retries to a channel explicitly selected in Live TV. Never retry a file or a stopped player.
    private bool TvReconnect(PlaybackState state)
    {
        if (_tvTuned == null || _engine == null || state is not (PlaybackState.Error or PlaybackState.Ended)) return false;
        if (_tvRetryAt != 0) return true;
        if (!_television.Reconnect || _tvAttempts >= 5 || state == PlaybackState.Ended && _engine.Length > 0) return false;
        if (_tvBackups.TryGetValue(_tvTuned.Address, out string? alternate))
        {
            _onBackup = !_onBackup;
            TvNetwork.Route(_tvTuned.Address, _onBackup ? alternate : null);
        }
        int seconds = 2 << _tvAttempts++;
        _tvRetryAt = Environment.TickCount64 + seconds * 1000;
        _tvStableSince = 0;
        _tvStatus = $"Reconnecting to {_tvTuned.Name}{(_onBackup ? " (backup)" : "")} in {seconds} s  ·  {_tvAttempts}/5";
        Notice(_tvStatus, seconds * 1000);
        _tvWindow?.SetStatus(_tvStatus, true, _tvCapture != null);
        return true;
    }

    private void TvToolsTick()
    {
        if (_tvTuned == null || _engine == null) return;
        long now = Environment.TickCount64;
        if (_tvCapture is { } recorder &&
            (recorder.State is PlaybackState.Error or PlaybackState.Ended or PlaybackState.Stopped ||
             now - _tvRecordingSince > 20000 && !HasCaptureData(recorder.FileName))) StopTvRecording();
        if (_tvRetryAt != 0)
        {
            if (!_television.Reconnect) StopPlayback();
            else if (now >= _tvRetryAt) Start(_index);
            return;
        }
        if (now - _tvSampleAt < 1000) return;
        var state = _engine.State;
        if (state == PlaybackState.Playing)
        {
            if (_tvStableSince == 0) _tvStableSince = now;
            if (now - _tvStableSince >= 10000) _tvAttempts = 0;
        }
        else _tvStableSince = 0;
        var quality = _engine.TvQuality();
        uint? sample = quality?.Bytes;
        string rate = _tvSample is uint prior && sample is uint current
            ? $"  ·  {unchecked(current - prior) * 8d / (now - _tvSampleAt) / 1000:0.00} Mbps" : "";
        if (_tvFrames is uint previous && quality is { } q && q.Displayed >= previous)
            rate += $"  ·  {(q.Displayed - previous) * 1000d / (now - _tvSampleAt):0.0} fps  ·  {q.Lost} dropped";
        _tvFrames = quality?.Displayed;
        _tvSampleAt = now;
        _tvSample = sample;
        string record = _tvCapture == null ? "" : "REC " + Clock(now - _tvRecordingSince) + "  ·  ";
        _tvStatus = $"{record}{_tvTuned.Name}{(_onBackup ? " (backup)" : "")}  ·  {state}{rate}  ·  Buffer {_buffer} ms";
        _tvWindow?.SetStatus(_tvStatus, true, _tvCapture != null);
        NowTitle.Text = _tvStatus;
    }

    private void ToggleRecording()
    {
        if (_tvCapture != null) { StopTvRecording(); return; }
        if (_tvTuned == null || Current is not { IsLocal: false } source || _engine == null) return;
        var choose = new OpenFolderDialog { Title = "Save a recording of the playing channel" };
        if (choose.ShowDialog((Window?)_tvWindow ?? this) != true || source != Current) return;
        try
        {
            _tvCapture = _engine.RecordTv(source, choose.FolderName);
            _tvRecordingSince = Environment.TickCount64;
            _tvWindow?.SetStatus("Starting recording…", true, true);
            Notice("Recording " + _tvTuned.Name);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            string failure = ex is InvalidDataException ? ex.Message : "Could not start recording. Check the folder and the stream.";
            Notice(failure);
            _tvWindow?.SetStatus(failure, true, false);
        }
    }

    private static bool HasCaptureData(string path)
    {
        try { return new FileInfo(path) is { Exists: true, Length: > 0 }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private void StopTvRecording(bool notify = true)
    {
        if (_tvCapture == null) return;
        string path = _tvCapture.FileName;
        _tvCapture.Dispose();
        _tvCapture = null;
        if (!notify) return;
        string result = HasCaptureData(path) ? "Recorded " + Path.GetFileName(path) : "No recording data. Check the stream and folder.";
        _tvWindow?.SetStatus(result, _tvTuned != null, false);
        Notice(result, 5500);
    }
}
