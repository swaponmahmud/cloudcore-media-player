using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Navigation;

namespace CloudCoreMediaPlayer;

public partial class AboutWindow : Window
{
    private readonly GitHubUpdates _updates;
    private readonly Version _installed;
    private CancellationTokenSource? _operation;
    private PlayerUpdate? _available;
    private UpdateInstaller? _installer;
    private bool _closed;

    public AboutWindow() : this(GitHubUpdates.Shared) { }

    internal AboutWindow(GitHubUpdates updates, Version? installed = null)
    {
        _updates = updates;
        InitializeComponent();
        var assembly = typeof(AboutWindow).Assembly;
        ProductLabel.Text = assembly.GetCustomAttribute<AssemblyProductAttribute>()!.Product;
        Title = $"About {ProductLabel.Text}";
        PublisherLabel.Text = $"Publisher: {assembly.GetCustomAttribute<AssemblyCompanyAttribute>()!.Company}";
        _installed = installed ?? assembly.GetName().Version!;
        VersionLabel.Text = $"Version {_installed.ToString(3)}";
        IncludePreviews.IsChecked = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Any(a => a.Key == "IncludePreviewUpdates" && a.Value == "true");
        var preferences = installed == null && !App.IsVerification ? PlayerData.Load() : null;
        if (preferences != null) IncludePreviews.IsChecked = preferences.PreviewUpdates;
        ResetUpdate();
        var website = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "Website").Value!;
        WebsiteLink.NavigateUri = new Uri(website, UriKind.Absolute);
        WebsiteLabel.Text = website;
        BanglaUi.Apply(this,MainWindow.InBangla);

        string Shortcut(string action, string fallback) => preferences?.Keys.GetValueOrDefault(action) ?? fallback;
        Shortcuts.ItemsSource = new KeyValuePair<string, string>[]
        {
            new(Shortcut("Play / pause","Space"), MainWindow.T("Play / pause")), new(Shortcut("Open files","Ctrl+O"), MainWindow.T("Open files")),
            new(Shortcut("Seek back","←")+"  "+Shortcut("Seek forward","→"), "Seek"), new(Shortcut("Open stream","Ctrl+U"), MainWindow.T("Open stream")),
            new(Shortcut("Volume up","↑")+"  "+Shortcut("Volume down","↓"), "Volume"), new(Shortcut("Playlist","Ctrl+L"), MainWindow.T("Playlist")),
            new(Shortcut("Full screen","F"), MainWindow.T("Full screen")), new(Shortcut("Subtitles","Ctrl+T"), MainWindow.T("Subtitles"))
        };
    }

    private void ChannelChanged(object sender, RoutedEventArgs e) => ResetUpdate();

    private void ResetUpdate()
    {
        _installer?.Dispose();
        _installer = null;
        _available = null;
        BrowserDownload.Visibility = Visibility.Collapsed;
        DownloadLink.NavigateUri = null;
        UpdateButton.Content = MainWindow.T("Check for updates");
        UpdateStatus.Text = "Check GitHub for a newer version of CC Player.";
        ReleaseLink.NavigateUri = new Uri(GitHubUpdates.Releases);
    }

    private async void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (_operation != null)
        {
            _operation.Cancel();
            return;
        }
        if (_installer != null)
        {
            try
            {
                _installer.Start();
                DialogResult = true;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
            {
                UpdateStatus.Text = "Setup did not start. Try again or download it from GitHub. Installing closes the player.";
            }
            return;
        }

        var release = _available;
        using var cancel = new CancellationTokenSource();
        _operation = cancel;
        IncludePreviews.IsEnabled = false;
        UpdateButton.Content = MainWindow.T("Cancel");
        UpdateProgress.Value = 0;
        UpdateProgress.IsIndeterminate = true;
        BrowserDownload.Visibility = Visibility.Collapsed;
        UpdateProgress.Visibility = Visibility.Visible;
        UpdateInstaller? pending = null;
        try
        {
            if (release == null)
            {
                UpdateStatus.Text = "Checking GitHub for updates…";
                bool previews = IncludePreviews.IsChecked == true;
                var next = await _updates.CheckAsync(_installed, previews, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                _available = next;
                if (next == null)
                    UpdateStatus.Text = previews ? "Your version is up to date." : "No newer stable version is available.";
                else
                {
                    ReleaseLink.NavigateUri = new Uri(next.Page);
                    DownloadLink.NavigateUri = new Uri(next.Download);
                    string label = next.IsPreview ? "pre-release" : "stable";
                    UpdateStatus.Text = $"Version {next.Version} ({label}) is available. Download size is {next.Size / 1048576d:F1} MiB.";
                }
            }
            else
            {
                UpdateStatus.Text = $"Downloading version {release.Version} from GitHub…";
                var progress = new Progress<int>(percent =>
                {
                    if (_operation != cancel || cancel.IsCancellationRequested) return;
                    UpdateProgress.IsIndeterminate = false;
                    UpdateProgress.Value = percent;
                    UpdateStatus.Text = percent < 100 ? $"Downloading version {release.Version} from GitHub… {percent}%"
                        : "Checking the SHA-256 checksum and installer details…";
                });
                var retrying = new Progress<int>(attempt =>
                {
                    if (_operation != cancel || cancel.IsCancellationRequested) return;
                    UpdateStatus.Text = $"Connection interrupted. Retrying download ({attempt}/{GitHubUpdates.Attempts})…";
                });
                pending = new UpdateInstaller();
                await pending.PrepareAsync(_updates, release, progress, cancel.Token, retrying);
                cancel.Token.ThrowIfCancellationRequested();
                _installer = pending;
                pending = null;
                UpdateStatus.Text = $"Version {release.Version} passed the checksum check. Save your playlist first. Install update opens Windows Setup and closes CC Player.";
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            UpdateStatus.Text = cancel.IsCancellationRequested ? "Cancelled. No changes were made."
                : release == null ? "GitHub did not respond. Retry the check or view releases on GitHub."
                : $"Download timed out after {GitHubUpdates.Attempts} attempts. Retry or choose Download in browser.";
        }
        catch (HttpRequestException ex)
        {
            UpdateStatus.Text = ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests
                ? "GitHub is limiting requests. Try again later or open the releases page."
                : "Could not reach the GitHub release. Check your connection and try again.";
        }
        catch (InvalidDataException ex)
        {
            ResetUpdate();
            UpdateStatus.Text = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            UpdateStatus.Text = "Could not save or verify the update. Check free space and permissions, then retry.";
        }
        finally
        {
            pending?.Dispose();
            _operation = null;
            if (!_closed)
            {
                UpdateProgress.Visibility = Visibility.Collapsed;
                BrowserDownload.Visibility = _available != null && _installer == null ? Visibility.Visible : Visibility.Collapsed;
                IncludePreviews.IsEnabled = true;
                UpdateButton.Content = MainWindow.T(_installer != null ? "Install update" : _available != null ? "Download update" : "Check for updates");
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _operation?.Cancel();
        _installer?.Dispose();
        base.OnClosed(e);
    }

    private void OpenWebsite(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        if (e.Uri.Scheme != Uri.UriSchemeHttps) return;
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not open the browser. Visit {e.Uri.AbsoluteUri}",
                Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void CloseDialog(object sender, RoutedEventArgs e) => Close();
}
