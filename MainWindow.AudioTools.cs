using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private static string AudioProfilePath => Path.Combine(PlayerData.Root, "audio.json");
    private long _sleepAt;
    private int _transition = -1; // -1 sequential, 0 preloaded, positive seconds of crossfade
    private readonly DispatcherTimer _musicClock = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private PlaybackEngine? _incoming;
    private MediaItem? _incomingItem;
    private bool _mixing, _preloadFailed;
    private long _sampledTime, _sampledAt;
    private bool _audioClosing;

    private void AudioToolsReady()
    {
        _musicClock.Tick += (_, _) =>
        {
            if (_engine == null || !_active || _audioClosing) return;
            if (!_prefs.LowMemory && _transition >= 0) MixUpcoming();
            DrawMusicView();
        };
        if (_testing || AudioProfile.Read(AudioProfilePath) is not { } profile) return;
        profile.Bands.CopyTo(_bands, 0);
        _eqEnabled = profile.Enabled;
        _preamp = profile.Preamp;
        _transition = profile.Transition;
        Volume.Maximum = profile.Boost ? 200 : 100;
        ApplyEqualizer();
    }

    private void AudioToolsClosing()
    {
        _audioClosing = true;
        AudioToolsStopped();
        _musicView?.Close();
        if (_testing || App.IsVerification) return;
        try { new AudioProfile(_bands, _preamp, _eqEnabled, Volume.Maximum > 100, _transition).Save(AudioProfilePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void AudioToolsTick()
    {
        if (_active && _engine?.StereoFailed == true)
        {
            _prefs.ProSound.Enabled = false;
            _prefs.ProSound.Output = "";
            ReloadPlayback(_rotation);
            Notice("Stereo output disconnected. Switched to Windows default audio.", 6500);
        }
        if (_sleepAt > 0 && Environment.TickCount64 >= _sleepAt)
        {
            _sleepAt = 0;
            if (_active) StopPlayback();
            Notice("Sleep timer ended.");
        }
        if (_mini != null) RefreshMini();
        if (_musicView != null && _engine != null && _active) _spectrum?.Sync(_engine, _speed);
    }

    private void AudioToolsStarting(MediaItem item)
    {
        _preloadFailed = false;
        _sampledTime = -1;
        if (!item.IsAudio) _mini?.Close();
        if (_musicView != null) PrepareMusicView(item);
        ApplyEqualizer();
        UpdateMusicClock();
    }

    private void AudioToolsStopped()
    {
        _musicClock.Stop();
        DropIncoming();
        _mini?.Close();
        if (_musicView != null) PrepareMusicView(null);
    }

    private void UpdateMusicClock() =>
        _musicClock.IsEnabled = _active && !_audioClosing &&
            (_musicView != null || (!_prefs.LowMemory && _transition >= 0 && Current is { IsMusicOnly: true, IsLocal: true }));

    internal void AddAudioTools(ContextMenu menu)
    {
        Add(menu, "Pro audio · EQ, surround & 8D…", ShowSound);
        AddCoverTools(menu);
        Add(menu, "Automatic lyrics…", LyricsOptions, _prefs.OnlineLyrics);
        Add(menu, "Music library…", ShowMusicLibrary);
        AddCollectionTools(menu);
        AddLiveEffects(menu);
        Add(menu, "Lyrics & spectrum…", ShowMusicView);
        Add(menu, "Mini player", ShowMiniPlayer, _mini != null);
        Add(menu, "Equalizer & presets…", ShowEqualizer);
        Add(menu, "Allow volume up to 200%", () =>
        {
            bool muted = _mute;
            Volume.Maximum = Volume.Maximum > 100 ? 100 : 200;
            _mute = muted;
            SyncVolume();
            UpdateDeck();
            Notice(Volume.Maximum > 100 ? "Volume boost enabled. Start low to avoid distortion." : "Maximum volume 100%");
        }, Volume.Maximum > 100);

        static void Choice(MenuItem list, string label, bool selected, Action choose)
        {
            var entry = new MenuItem { Header = T(label), IsChecked = selected };
            entry.Click += (_, _) => choose();
            list.Items.Add(entry);
        }
        var advance = new MenuItem { Header = T("Song transitions"), ToolTip = "For consecutive local songs at normal speed" };
        foreach (int seconds in new[] { -1, 0, 2, 4, 6 })
        {
            string text = seconds switch { -1 => "Standard", 0 => "Gapless (preload)", _ => $"Crossfade · {seconds} seconds" };
            Choice(advance, text, _transition == seconds, () =>
            {
                DropIncoming();
                _preloadFailed = false;
                _transition = seconds;
                UpdateMusicClock();
                Notice(seconds == -1 ? "Standard playback" : $"{text} · consecutive local songs at normal speed");
            });
        }
        menu.Items.Add(advance);
        var sleep = new MenuItem { Header = _sleepAt == 0 ? T("Sleep timer") :
            $"Sleep timer · {Clock(_sleepAt - Environment.TickCount64)} left" };
        foreach (int minutes in new[] { 0, 5, 10, 15, 30, 45, 60, 90, 120 })
            Choice(sleep, minutes == 0 ? "Off" : $"{minutes} minutes", _sleepAt == 0 && minutes == 0, () =>
            {
                _sleepAt = minutes == 0 ? 0 : Environment.TickCount64 + minutes * 60000L;
                Notice(minutes == 0 ? "Sleep timer off" : $"Playback will stop in {minutes} minutes.");
            });
        menu.Items.Add(sleep);
    }

    private bool PlayWithAudioTransition(MediaItem item)
    {
        if (_engine == null) return false;
        // The normal Start path updates queue selection, history, skins and track labels.
        // Promote the exact preloaded player so that a faded-in track never restarts.
        if (_incoming != null && ReferenceEquals(_incomingItem, item) &&
            _incoming.State is PlaybackState.Playing or PlaybackState.Paused)
        {
            var outgoing = _engine;
            _engine = _incoming;
            _incoming = null;
            _incomingItem = null;
            _mixing = false;
            _resume = 0;
            SyncVolume();
            _engine.Pause(false);
            outgoing.Dispose();
            return true;
        }
        DropIncoming();
        return _engine.Play(item, _hardware, _buffer);
    }

    private void DropIncoming()
    {
        _incoming?.Dispose();
        if (_incoming != null && !_audioClosing) SyncVolume();
        _incoming = null;
        _incomingItem = null;
        _mixing = false;
    }

    private void MixUpcoming()
    {
        if (_engine == null || _index < 0 || _shuffle || _repeat == 2 || _speed != 1 ||
            Current is not { IsLocal: true, IsMusicOnly: true } || _index + 1 >= _items.Count ||
            _items[_index + 1] is not { IsLocal: true, IsMusicOnly: true } next)
        {
            if (_incoming != null) DropIncoming();
            return;
        }
        if (_incomingItem != null && !ReferenceEquals(next, _incomingItem)) DropIncoming();
        if (_engine.State != PlaybackState.Playing)
        {
            if (_engine.State == PlaybackState.Paused && _mixing && _incoming?.State == PlaybackState.Playing)
                _incoming.Pause(true);
            _sampledTime = -1;
            return;
        }
        if (_preloadFailed || !_loaded || !_engine.Seekable || _engine.Length < 1500) return;
        long now = Environment.TickCount64, time = _engine.Time;
        if (_sampledTime != time) { _sampledTime = time; _sampledAt = now; }
        long remaining = _engine.Length - time - Math.Min(400, now - _sampledAt);
        int fade = Math.Min(_transition * 1000, (int)Math.Min(6000, _engine.Length / 2));
        if (remaining > fade + 2200 || (_mixing && remaining > fade + 650))
        {
            if (_incoming != null) DropIncoming();
            return;
        }
        if (_incoming == null)
        {
            try { _incoming = _engine.OpenMusic(next, Surface.Handle); }
            catch (InvalidOperationException) { _incoming = null; }
            if (_incoming == null) { _preloadFailed = true; return; }
            _incomingItem = next;
            _incoming.Equalize(_eqEnabled ? _bands : null, _preamp);
            return;
        }
        var state = _incoming.State;
        if (state is PlaybackState.Error or PlaybackState.Ended)
        {
            DropIncoming();
            _preloadFailed = true;
            return;
        }
        if (state is not (PlaybackState.Playing or PlaybackState.Paused)) return;
        if (_incoming.Length > 0) fade = (int)Math.Min(fade, _incoming.Length / 2);
        if (!_mixing && remaining > fade + 65)
        {
            // Some inputs ignore :start-paused. Cue them while they are still muted.
            if (state == PlaybackState.Playing)
            {
                _incoming.Pause(true);
                _incoming.Seek(0);
            }
            return;
        }
        _mixing = true;
        double fraction = fade == 0 ? 1 : Math.Clamp(1 - remaining / (double)fade, 0, 1);
        _incoming.Volume((int)Math.Round(Volume.Value * fraction), _mute);
        if (state == PlaybackState.Paused) _incoming.Pause(false);
        if (fade > 0) _engine.Volume((int)Math.Round(Volume.Value * (1 - fraction)), _mute);
    }
}
