using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using static CloudCoreMediaPlayer.NetworkPanel;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private void OpenSharing()
    {
        if (_shareWindow != null) { _shareWindow.Activate(); return; }
        List<LanAddress> interfaces;
        try { interfaces = LanAddress.Available(); }
        catch { Notice("Could not list local network adapters."); return; }
        if (interfaces.Count == 0) { Notice("Connect to your trusted private IPv4 network first."); return; }
        var panel = new NetworkPanel(this, "Devices and phone remote",
            "Use only on trusted Wi-Fi. Connections use local HTTP without encryption. Closing this window stops all sharing. Your firewall settings are left unchanged.");
        var adapter = panel.Field("PC network address", new ComboBox { ItemsSource = interfaces, SelectedIndex = 0 });
        panel.Note("Phone remote   ·   Scan the QR with your phone camera, or type the URL and code. Keep both private. Only playback controls are available.");
        var pairing = new Image { Width = 185, Height = 185, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 8) };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(pairing, System.Windows.Media.BitmapScalingMode.NearestNeighbor);
        System.Windows.Automation.AutomationProperties.SetName(pairing, "Private phone pairing QR");
        panel.Actions().Children.Add(pairing);
        var remoteStatus = panel.Note("Remote off");
        remoteStatus.FontSize = 17;
        var phoneRow = panel.Actions();
        LanService? control = null, share = null;
        PhoneRemote? remote = null;
        PlaybackEngine.CastSession? cast = null;
        void StopRemote()
        {
            control?.Dispose();
            control = null;
            remote = null;
            pairing.Source = null;
            pairing.Visibility = Visibility.Collapsed;
            remoteStatus.Text = "Remote off";
        }
        Command(phoneRow, "Start remote", () =>
        {
            StopRemote();
            if (adapter.SelectedItem is not LanAddress local) return;
            try
            {
                var identity = new object();
                remoteStatus.Tag = identity;
                remote = new PhoneRemote(cmd =>
                {
                    if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(() =>
                    {
                        if (control?.Stopped == false && remoteStatus.Tag == identity && panel.IsVisible)
                            RemoteCommand(cmd);
                    });
                });
                control = new LanService(local, remote, null);
                pairing.Source = PairingQr.Image(PairingQr.PairingLink(control.Url, remote.Code));
                pairing.Visibility = Visibility.Visible;
                remoteStatus.Text = $"{control.Url}    ·    Code {remote.Code}    ·    2 h";
            }
            catch (Exception) { StopRemote(); remoteStatus.Text = "Could not open this local address."; }
        }, true);
        Command(phoneRow, "Stop", StopRemote);

        panel.Note("DLNA / UPnP   ·   All devices on the selected subnet can browse and play the single file you select. No pairing is required.");
        var shareStatus = panel.Note("Server off");
        void StopShare() { share?.Dispose(); share = null; shareStatus.Text = "Server off"; }
        var shareRow = panel.Actions();
        Command(shareRow, "Share one file…", () =>
        {
            if (adapter.SelectedItem is not LanAddress local || ChooseLocal() is not { } file) return;
            StopShare();
            try
            {
                share = new LanService(local, null, file);
                shareStatus.Text = $"CC Player   ·   {Path.GetFileName(file)}\n{share.Url}/media";
            }
            catch (Exception) { shareStatus.Text = "Cannot share. Check the file format, permissions and SSDP port 1900."; }
        }, true);
        Command(shareRow, "Stop", StopShare);
        panel.Note("Chromecast   ·   Start a local file on your receiver. VLC can serve the cast stream over other active interfaces. Use trusted networks only.");
        var ip = panel.Field("Receiver IPv4 address", new TextBox());
        var castStatus = panel.Note("Casting off");
        void StopCast() { cast?.Dispose(); cast = null; castStatus.Text = "Casting off"; }
        var castRow = panel.Actions();
        Command(castRow, "Cast file…", () =>
        {
            if (adapter.SelectedItem is not LanAddress local || !IPAddress.TryParse(ip.Text.Trim(), out var receiver) ||
                !local.Contains(receiver) || receiver.Equals(local.Address))
            { castStatus.Text = "Enter a receiver address on your selected subnet."; return; }
            if (_engine == null || ChooseLocal() is not { } file) return;
            StopCast();
            try
            {
                cast = _engine.Cast(file, receiver, local);
                if (_engine.State == PlaybackState.Playing) _engine.Pause(true);
                castStatus.Text = "Connecting to receiver…";
            }
            catch (Exception) { castStatus.Text = "Could not start casting. Check the file and receiver."; }
        }, true);
        Command(castRow, "Stop", StopCast);
        string? ChooseLocal()
        {
            var file = new OpenFileDialog { Title = "Choose one local audio or video file", Filter = MediaFiles.Filter, AddToRecent = false };
            if (file.ShowDialog(panel) != true) return null;
            if (MediaFiles.IsLocalPath(file.FileName) && LibrarySource.Playable(file.SafeFileName)) return file.FileName;
            MessageBox.Show(panel, "Choose one supported local audio or video file.", "CC Player");
            return null;
        }
        adapter.SelectionChanged += (_, _) => { StopRemote(); StopShare(); StopCast(); };
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        refresh.Tick += (_, _) =>
        {
            if (remote?.Expired == true || control?.Stopped == true) StopRemote();
            if (share?.Stopped == true) StopShare();
            if (cast != null)
            {
                var state = cast.State;
                if (state is PlaybackState.Error or PlaybackState.Ended or PlaybackState.Stopped) StopCast();
                castStatus.Text = state == PlaybackState.Error ? "Cast failed. Check access, codec and receiver." : "Chromecast · " + state;
            }
        };
        panel.Closed += (_, _) =>
        {
            refresh.Stop();
            StopRemote();
            StopShare();
            StopCast();
            _shareWindow = null;
        };
        _shareWindow = panel;
        refresh.Start();
        panel.Show();
    }

    private void RemoteCommand(string command)
    {
        if (!IsEnabled || _engine == null) return;
        switch (command)
        {
            case "toggle" when _items.Count > 0: PlayPause(this, new RoutedEventArgs()); break;
            case "next" when _items.Count > 0: Start((_index + 1) % _items.Count); break;
            case "previous" when _items.Count > 0: Start((_index + _items.Count - 1) % _items.Count); break;
            case "quieter": Volume.Value = Math.Max(Volume.Minimum, Volume.Value - 5); break;
            case "louder": Volume.Value = Math.Min(Volume.Maximum, Volume.Value + 5); break;
            case "mute": Mute(this, new RoutedEventArgs()); break;
            case "back": _engine.Seek(_engine.Time - 10000); break;
            case "forward": _engine.Seek(_engine.Time + 10000); break;
        }
    }

    private void OpenNetworkLibrary()
    {
        var panel = new NetworkPanel(this, "Network library",
            "Browse one remote folder. Download a selected track or video to a local folder for playback. Credentials are never saved.");
        var protocol = panel.Field("Protocol", new ComboBox { ItemsSource = new[] { "SMB", "SFTP", "FTPS", "FTP" }, SelectedIndex = 0 });
        var hint = panel.Note();
        var host = panel.Field("Server name or IPv4 address", new TextBox());
        var port = panel.Field("Port", new TextBox());
        var folder = panel.Field("Folder (SMB starts with a share name)", new TextBox { Text = "/" });
        var user = panel.Field("Username", new TextBox());
        var secret = panel.Field("Password for explicit FTPS", new PasswordBox());
        var list = panel.Field("Available media", new ListBox { Height = 114 });
        var status = panel.Note();
        var row = panel.Actions();
        var browse = Command(row, "List files", primary: true);
        var play = Command(row, "Download and play…");
        play.IsEnabled = false;
        Command(row, "Close", panel.Close);
        LibrarySource? current = null;
        CancellationTokenSource? pending = null;

        void Configure()
        {
            string mode = (string)protocol.SelectedItem;
            port.Text = mode switch { "SMB" => "", "SFTP" => "22", _ => "21" };
            port.IsEnabled = mode != "SMB";
            user.IsEnabled = mode is "SFTP" or "FTPS";
            secret.IsEnabled = mode == "FTPS";
            user.Clear();
            secret.Clear();
            hint.Text = mode switch
            {
                "SMB" => "Windows account access. Only connect to a trusted server.",
                "SFTP" => "Uses Windows OpenSSH with a trusted host key and an existing SSH key.",
                "FTPS" => "Explicit TLS. The server must have a trusted certificate.",
                _ => "Anonymous, unencrypted FTP. Use FTPS to sign in."
            };
        }
        Configure();
        protocol.SelectionChanged += (_, _) => Configure();
        void Reset()
        {
            current = null;
            list.ItemsSource = null;
            play.IsEnabled = false;
        }
        foreach (var field in new[] { host, user, folder, port }) field.TextChanged += (_, _) => Reset();
        secret.PasswordChanged += (_, _) => Reset();
        panel.Closing += (_, _) => pending?.Cancel();
        async Task Run(bool download)
        {
            if (pending != null) return;
            using var timeout = new CancellationTokenSource(download ? TimeSpan.FromHours(2) : TimeSpan.FromSeconds(45));
            pending = timeout;
            browse.IsEnabled = play.IsEnabled = false;
            protocol.IsEnabled = false;
            foreach (var field in new[] { host, user, folder, port }) field.IsReadOnly = true;
            bool hasSecret = secret.IsEnabled;
            secret.IsEnabled = false;
            try
            {
                if (!download)
                {
                    Reset();
                    status.Text = "Listing files…";
                    var source = new LibrarySource((string)protocol.SelectedItem, host.Text, port.Text, folder.Text, user.Text, secret.Password);
                    var entries = await Task.Run(() => source.List(timeout.Token), timeout.Token);
                    if (!panel.IsVisible) return;
                    current = source;
                    list.ItemsSource = entries;
                    status.Text = $"{entries.Length} playable files found";
                }
                else if (current is { } source && list.SelectedItem is string name)
                {
                    var choose = new OpenFolderDialog { Title = "Download to a local folder", AddToRecent = false };
                    if (choose.ShowDialog(panel) != true) return;
                    status.Text = "Downloading… Close this window to cancel.";
                    string destination = choose.FolderName;
                    string file = await Task.Run(() => source.Save(name, destination, timeout.Token), timeout.Token);
                    if (!panel.IsVisible) return;
                    panel.Close();
                    Import([file], true);
                }
            }
            catch (InvalidDataException ex) { status.Text = ex.Message; }
            catch (Exception) { status.Text = "Could not finish. Check the address, access, available space or connection."; }
            finally
            {
                pending = null;
                protocol.IsEnabled = browse.IsEnabled = true;
                play.IsEnabled = list.SelectedItem != null && current != null;
                foreach (var field in new[] { host, user, folder, port }) field.IsReadOnly = false;
                secret.IsEnabled = hasSecret;
            }
        }
        list.SelectionChanged += (_, _) => play.IsEnabled = pending == null && current != null && list.SelectedItem != null;
        browse.Click += async (_, _) => await Run(false);
        play.Click += async (_, _) => await Run(true);
        panel.ShowDialog();
        secret.Clear();
    }
}
