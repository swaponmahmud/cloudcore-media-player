using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static CloudCoreMediaPlayer.NetworkPanel;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private readonly ObservableCollection<TvSchedule> _tvJobs = [];
    private readonly Dictionary<string, string> _tvBackups = new(StringComparer.Ordinal);
    private bool _onBackup;
    private long _nextJobCheck;
    private NetworkPanel? _shareWindow;
    private NetworkPanel? _qualityWindow;

    private void AddNetworkTools(ContextMenu menu)
    {
        Add(menu, "Import Xtream Codes…", ImportXtream);
        Add(menu, "Multiview · 4, 9 or 16 channels…", OpenMultiview);
        Add(menu, "Pause and rewind live TV…", OpenReplay);
        Add(menu, "Scheduled recordings…", OpenSchedules);
        Add(menu, "Backup stream…", OpenBackup);
        Add(menu, "Live TV quality monitor…", ShowTvQuality);
        Add(menu, "Network library · FTP, SFTP, SMB…", OpenNetworkLibrary);
        Add(menu, "Chromecast, DLNA and phone remote…", OpenSharing);
    }

    private void ShowTvQuality()
    {
        if (_qualityWindow != null) { _qualityWindow.Activate(); return; }
        var panel = new NetworkPanel(this, "Live TV quality",
            "Bitrate and displayed frames per second are measured over the last sample. Dropped frames count from the start of this connection.");
        var quality = panel.Note(_tvStatus);
        quality.FontSize = 18;
        var resolution = panel.Note();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            quality.Text = _tvStatus;
            resolution.Text = _tvTuned != null && _engine?.HasVideo == true ? "Picture   ·   " + _engine.Resolution : "";
        };
        panel.Closed += (_, _) => { timer.Stop(); _qualityWindow = null; };
        _qualityWindow = panel;
        timer.Start();
        panel.Show();
    }

    private void ImportXtream()
    {
        var panel = new NetworkPanel(this, "Xtream Codes", "Load live TV from your provider. Credentials stay in this session. Channels replace the guide's current list.");
        var address = panel.Field("HTTPS server, including port if required", new TextBox { Text = "https://" });
        var user = panel.Field("Username", new TextBox { MaxLength = 512 });
        var password = panel.Field("Password", new PasswordBox { MaxLength = 512 });
        var message = panel.Note();
        var actions = panel.Actions();
        using var cts = new CancellationTokenSource();
        panel.Closing += (_, _) => cts.Cancel();
        var load = Command(actions, "Load channels", primary: true);
        load.Click += async (_, _) =>
        {
            message.Text = "Loading live channels…";
            load.IsEnabled = false;
            try
            {
                var channels = await TvNetwork.Xtream(address.Text.Trim(), user.Text.Trim(), password.Password, cts.Token);
                if (!panel.IsVisible) return;
                _television.SetChannels(channels);
                panel.DialogResult = true;
            }
            catch (InvalidDataException ex) { message.Text = ex.Message; }
            catch (Exception) { message.Text = "Could not load channels. Check the HTTPS address, credentials and connection."; }
            finally { password.Clear(); load.IsEnabled = true; }
        };
        Command(actions, "Cancel", panel.Close);
        if (panel.ShowDialog() == true) OpenTv();
    }

    private void OpenBackup()
    {
        if (_tvTuned is not { } channel) { Notice("Play a Live TV channel first."); return; }
        var panel = new NetworkPanel(this, "Backup stream", $"When {channel.Name} fails, alternate between its primary stream and your backup during retries. This setting lasts until you quit CC Player.");
        var box = panel.Field("Backup URL (HTTP, HTTPS, UDP or RTSP)", new PasswordBox { MaxLength = 4096 });
        var message = panel.Note(_tvBackups.ContainsKey(channel.Address) ? "A backup is already configured. Enter another to replace it." : "");
        var buttons = panel.Actions();
        Command(buttons, "Save and enable", () =>
        {
            if (!MediaFiles.TryStream(box.Password, out var stream) || stream.Source == channel.Address)
            {
                message.Text = "Provide a valid, different stream URL.";
                return;
            }
            _tvBackups[channel.Address] = stream.Source;
            _television.Reconnect = true;
            panel.Close();
        }, true);
        Command(buttons, "Remove backup", () =>
        {
            _tvBackups.Remove(channel.Address);
            TvNetwork.Route(channel.Address, null);
            if (_tvTuned == channel && _onBackup) { _onBackup = false; Start(_index); }
            panel.Close();
        });
        panel.ShowDialog();
    }

    private void OpenSchedules()
    {
        var panel = new NetworkPanel(this, "Scheduled recordings", "Keep CC Player open and your PC awake. Jobs use local time, an extra stream connection and a local .ts file. Closing the app cancels all jobs.");
        var channels = panel.Field("Channel", new ComboBox { ItemsSource = _television.Channels, DisplayMemberPath = "Name",
            SelectedItem = _tvTuned ?? _television.Channels.FirstOrDefault(), IsTextSearchEnabled = true, MaxDropDownHeight = 250 });
        var when = panel.Field("Local start (yyyy-MM-dd HH:mm)", new TextBox { Text = DateTime.Now.AddMinutes(1).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) });
        var duration = panel.Field("Duration in minutes (1–720)", new TextBox { Text = "30" });
        var status = panel.Note(channels.Items.Count == 0 ? "Load channels from the TV guide or Xtream Codes first." : "");
        var list = panel.Field("Jobs in this session", new ListBox { ItemsSource = _tvJobs, Height = 108 });
        var actions = panel.Actions();
        Command(actions, "Schedule…", () =>
        {
            if (channels.SelectedItem is not TvChannel channel ||
                !DateTimeOffset.TryParseExact(when.Text, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var start) ||
                start < DateTimeOffset.Now.AddMinutes(-1) || start > DateTimeOffset.Now.AddYears(1) ||
                !int.TryParse(duration.Text, out int minutes) || minutes is < 1 or > 720)
            { status.Text = "Select a channel and a valid time within the next year. Use a duration of 1 to 720 minutes."; return; }
            if (_tvJobs.Count >= 8) { status.Text = "You can schedule up to eight recordings."; return; }
            var folder = new OpenFolderDialog { Title = "Choose a local folder for the recording" };
            if (folder.ShowDialog(panel) != true) return;
            if (!MediaFiles.IsLocalPath(folder.FolderName) || folder.FolderName.IndexOfAny(['{', '}', '\'', '"', '#', ',']) >= 0)
            { status.Text = "Select a local folder with a simple name."; return; }
            _tvJobs.Add(new TvSchedule(channel, folder.FolderName, start, start.AddMinutes(minutes)));
            status.Text = "Scheduled. You can close this dialog.";
        }, true);
        Command(actions, "Cancel selected", () =>
        {
            if (list.SelectedItem is not TvSchedule job) return;
            job.Capture?.Dispose();
            _tvJobs.Remove(job);
            status.Text = "Cancelled. Partial recordings are kept.";
        });
        Command(actions, "Close", panel.Close);
        panel.ShowDialog();
    }

    private void NetworkTick()
    {
        CheckProviderNetwork();
        if (_tvJobs.Count == 0 || _engine == null || Environment.TickCount64 < _nextJobCheck) return;
        _nextJobCheck = Environment.TickCount64 + 1000;
        var now = DateTimeOffset.Now;
        foreach (var job in _tvJobs.ToArray())
        {
            if (job.Due(now))
            {
                try
                {
                    job.Capture = _engine.RecordTv(new MediaItem(job.Channel.Address, job.Channel.Name), job.Folder);
                    _tvJobs[_tvJobs.IndexOf(job)] = job;
                    Notice("Scheduled recording started · " + job.Channel.Name);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
                {
                    _tvJobs.Remove(job);
                    Notice("Scheduled recording failed. Check the folder and stream.", 6500);
                }
            }
            else if (now >= job.End || job.Capture?.State is PlaybackState.Error or PlaybackState.Ended or PlaybackState.Stopped)
            {
                job.Capture?.Dispose();
                _tvJobs.Remove(job);
                Notice(job.Capture != null && HasCaptureData(job.Capture.FileName)
                    ? "Recording saved · " + Path.GetFileName(job.Capture.FileName)
                    : "Recording missed or stream unavailable · " + job.Channel.Name, 6500);
            }
        }
    }

    private void NetworkClosing()
    {
        EndProviderNetwork();
        _shareWindow?.Close();
        _qualityWindow?.Close();
        foreach (var job in _tvJobs) job.Capture?.Dispose();
        _tvJobs.Clear();
        _tvBackups.Clear();
        TvNetwork.Clear();
    }

    private void OpenMultiview()
    {
        var lineup = _television.Lineup;
        if (lineup.Count == 0) { Notice("Load a channel list in the TV guide first."); return; }
        var panel = new NetworkPanel(this, "Multiview", "Select a starting channel. Tiles follow the current channel order. Each uses a separate connection, so check your provider's stream limit. Opening tiles stops main playback and manual TV recording.");
        var first = panel.Field("Start with", new ComboBox { ItemsSource = lineup, DisplayMemberPath = "Name", SelectedIndex = Math.Max(0, lineup.FindIndex(c => c == _tvTuned)) });
        int count = 4;
        var row = panel.Actions();
        foreach (int n in new[] { 4, 9, 16 })
            Command(row, n + " tiles", () => { count = n; panel.DialogResult = true; }, n == 4);
        if (panel.ShowDialog() != true || first.SelectedIndex < 0) return;
        int offset = first.SelectedIndex;
        var tiles = lineup.Skip(offset).Concat(lineup.Take(offset)).Take(count).ToArray();
        if (_active) StopPlayback();
        var view = new TvMosaic(this, tiles, count);
        if (view.ShowDialog() == true && view.Selected != null) PlayChannel(view.Selected);
    }

    private void OpenReplay()
    {
        if (_tvTuned is not { } channel || _engine == null) { Notice("Play a Live TV channel first."); return; }
        string source = TvNetwork.Resolve(new MediaItem(channel.Address, channel.Name)).Source;
        var panel = new NetworkPanel(this, "Pause and rewind live TV", "Start a fresh buffer for " + channel.Name + ". Recording stops at 2 GB or 60 minutes. Existing manual recording will stop. Closing the replay window deletes this temporary buffer and returns to live TV.");
        Command(panel.Actions(), "Start buffering", () => panel.DialogResult = true, true);
        if (panel.ShowDialog() != true) return;
        try
        {
            StopPlayback();
            using var capture = _engine.RecordTv(new MediaItem(source, channel.Name), Path.GetTempPath());
            new TvReplay(this, capture).ShowDialog();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        { Notice("Replay needs a writable local temporary folder and a recordable live stream."); }
        if (IsLoaded) PlayChannel(channel);
    }
}
