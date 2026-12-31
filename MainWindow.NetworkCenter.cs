using System.IO;
using System.Net.NetworkInformation;
using System.Windows;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private MediaServers _providers = new();
    private CancellationTokenSource? _presence;
    private MediaCenterWindow? _center;
    private bool _networkStarted, _lastPrivateMode, _networkChanged;
    private string _networkSummary = "Automatic detection off";

    private void NetworkReady()
    {
        if (_testing || App.IsVerification || _networkStarted) return;
        _networkStarted = true;
        _providers = MediaServers.Load(PlayerData.Root);
        _lastPrivateMode = _prefs.PrivateMode;
        try { NetworkChange.NetworkAddressChanged += ProviderNetworkChanged; }
        catch (NetworkInformationException) { }
        DetectProviders();
    }

    private void ProviderNetworkChanged(object? sender, EventArgs args)
    {
        if (!Dispatcher.HasShutdownStarted)
            Dispatcher.BeginInvoke(() => _networkChanged = true);
    }

    private void CheckProviderNetwork()
    {
        if (!_networkStarted || !_networkChanged && _lastPrivateMode == _prefs.PrivateMode) return;
        _lastPrivateMode = _prefs.PrivateMode;
        _networkChanged = false;
        DetectProviders();
    }

    private async void DetectProviders()
    {
        _presence?.Cancel();
        _presence = null;
        void Show(string status)
        {
            _networkSummary = status;
            _center?.SetPresence(status);
        }
        if (!_networkStarted || !_providers.Detect || _prefs.PrivateMode)
        {
            Show(_prefs.PrivateMode ? "Private session · Automatic detection off" : "Automatic detection off");
            return;
        }
        Show("Checking configured servers…");
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        _presence = limit;
        try
        {
            var statuses = await Task.WhenAll(MediaServers.Presence(_providers.Movies, limit.Token),
                MediaServers.Presence(_providers.Television, limit.Token));
            if (_networkStarted && _presence == limit && !_prefs.PrivateMode)
                Show("Library · " + statuses[0] + "     TV · " + statuses[1]);
        }
        catch (Exception)
        {
            if (_presence == limit) Show("Could not check the configured servers");
        }
        finally { if (_presence == limit) _presence = null; }
    }

    private string SaveProviders(MediaServers servers)
    {
        _providers = servers;
        DetectProviders();
        if (_prefs.PrivateMode || _testing || App.IsVerification)
            return "Server changes apply to this session only.";
        try
        {
            if (_providers.Persist(PlayerData.Root)) return "Saved. Choose Library to load the catalog.";
            return "Custom query strings are kept only for this session.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { return "Could not save locally. Changes will last until exit."; }
    }

    private void OpenMediaCenter()
    {
        if (_center != null) { _center.Activate(); return; }
        var center = new MediaCenterWindow(_providers, _networkSummary, SaveProviders,
            _prefs.PrivateMode || _testing || App.IsVerification) { Owner = this };
        _center = center;
        try { center.ShowDialog(); }
        finally { _center = null; }
        if (center.ShowTv) OpenProviderTv();
        else if (center.Chosen is { Folder: false } item)
        {
            var entry = new MediaItem(item.Source.AbsoluteUri, item.Title);
            int index = _items.IndexOf(entry);
            if (index < 0) { index = _items.Count; _items.Add(entry); }
            Start(index);
        }
    }

    private void OpenProviderTv() => ShowTvGuide(true);

    private void EndProviderNetwork()
    {
        if (_networkStarted) NetworkChange.NetworkAddressChanged -= ProviderNetworkChanged;
        _networkStarted = false;
        _presence?.Cancel();
        _presence = null;
    }
}
