using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

internal sealed record TvRow(TvChannel Channel, int Number, string Star);

public partial class TvWindow : Window
{
    private readonly TvLibrary _library;
    private readonly Action _record;
    private readonly CancellationTokenSource _closing = new();
    private readonly SemaphoreSlim _slots = new(4);
    private readonly Dictionary<Uri, Task<BitmapImage?>> _logos = [];
    private List<TvChannel> _visible = [];
    private bool _updating;
    private int _minute = -1;
    internal TvChannel? Selection => (Stations.SelectedItem as TvRow)?.Channel;
    internal string ProviderUrl { get; init; } = new MediaServers().Television;

    internal TvWindow(TvLibrary library, TvChannel? current, Action record)
    {
        _library = library;
        _record = record;
        InitializeComponent();
        Reconnect.IsChecked = library.Reconnect;
        Logos.IsChecked = library.Logos;
        SetFilters(current);
    }

    internal void SetStatus(string message, bool live, bool recording)
    {
        Playing.Text = message;
        Capture.IsEnabled = live;
        Capture.Content = recording ? "Stop recording" : "Record…";
        if (_minute != DateTime.Now.Minute) ShowGuide();
    }

    private void SetFilters(TvChannel? current)
    {
        _updating = true;
        Query.Text = _library.Filter;
        OnlyStars.IsChecked = _library.OnlyFavourites;
        var groups = _library.Channels.Select(c => c.Group).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase).ToList();
        groups.Insert(0, "All categories");
        Category.ItemsSource = groups;
        Category.SelectedIndex = Math.Max(0, groups.IndexOf(_library.Category ?? ""));
        _updating = false;
        Refresh(current);
    }

    private void Refresh(TvChannel? current)
    {
        _visible = _library.Visible();
        Stations.ItemsSource = _visible.Select((c, i) => new TvRow(c, i + 1, _library.Favourite(c) ? "★" : "")).ToList();
        Counter.Text = $"{_visible.Count:N0} of {_library.Channels.Count:N0} channels";
        EmptyMessage.Text = _library.Channels.Count == 0 ? "Load a channel list to start watching." :
            _visible.Count == 0 ? "No matching channels" : "";
        if (_visible.Count > 0)
        {
            Stations.SelectedIndex = Math.Max(0, _visible.FindIndex(c => c.Address == current?.Address));
            Stations.ScrollIntoView(Stations.SelectedItem);
        }
        ShowGuide();
    }

    private void ShowGuide()
    {
        var now = DateTimeOffset.Now;
        _minute = now.Minute;
        var channel = Selection;
        Play.IsEnabled = Star.IsEnabled = channel != null;
        SelectedName.Text = channel?.Name ?? "TV guide";
        Star.Content = channel != null && _library.Favourite(channel) ? "★  Favourited" : "☆  Favourite";
        var shows = channel == null ? [] : _library.Guide.Schedule(channel, now).ToList();
        GuideHint.Text = _library.Guide.Count == 0 ? "Load an XMLTV guide for programme times." :
            channel == null ? "Select a channel." :
            shows.Count == 0 ? "No current listings for this channel." :
            shows[0].Start <= now ? "Now and next  ·  Local time" : "Coming up  ·  Local time";
        Schedule.ItemsSource = shows;
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (_updating || !IsInitialized) return;
        _library.Filter = Query.Text.Trim();
        _library.Category = Category.SelectedIndex <= 0 ? null : (string?)Category.SelectedItem;
        _library.OnlyFavourites = OnlyStars.IsChecked == true;
        Refresh(Selection);
    }

    private void StationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsInitialized) ShowGuide();
    }

    private void StarClick(object sender, RoutedEventArgs e)
    {
        if (Selection is not { } channel) return;
        if (!_library.Toggle(channel)) Message.Text = "Could not save favourites. The change lasts for this session only.";
        Refresh(channel);
    }

    private void ReconnectClick(object sender, RoutedEventArgs e) => _library.Reconnect = Reconnect.IsChecked == true;
    private void RecordClick(object sender, RoutedEventArgs e) => _record();
    private void PlayClick(object sender, RoutedEventArgs e)
    {
        if (Selection == null) return;
        _library.Lineup = _visible;
        DialogResult = true;
    }

    private void PlayDouble(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(Stations, element) is ListBoxItem)
            PlayClick(sender, e);
    }

    private void StationKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        PlayClick(sender, e);
    }

    private void UrlKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !LoadList.IsEnabled) return;
        e.Handled = true;
        ReadChannels(sender, e);
    }

    private async void ReadChannels(object sender, RoutedEventArgs e) => await LoadSource(false);
    private async void AmaderClick(object sender, RoutedEventArgs e) => await LoadProvider();
    internal Task LoadProvider() => LoadSource(false, provider: true);
    private async void ReadGuide(object sender, RoutedEventArgs e) => await LoadSource(true);
    private async void OpenFile(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Open channel list or guide",
            Filter = "Channel list or guide|*.m3u;*.m3u8;*.json;*.xml;*.xmltv;*.gz"
        };
        if (picker.ShowDialog(this) == true)
            await LoadSource(Path.GetExtension(picker.FileName).ToLowerInvariant() is ".xml" or ".xmltv" or ".gz", picker.FileName);
    }

    private async Task LoadSource(bool guide, string? path = null, bool provider = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var token = timeout.Token;
        Amader.IsEnabled = Endpoint.IsEnabled = LoadList.IsEnabled = LoadGuide.IsEnabled = Browse.IsEnabled = false;
        Message.Text = guide ? "Loading TV guide…" : "Loading channels…";
        try
        {
            if (provider)
            {
                Message.Text = "Connecting to AmaderFTP TV…";
                var stations = await ProviderCatalog.Live(MediaServers.Endpoint(ProviderUrl), token);
                token.ThrowIfCancellationRequested();
                _library.SetChannels(stations);
                _logos.Clear();
                SetFilters(null);
                Message.Text = "AmaderFTP TV · Double-click a channel to play. Change the feed in Media center → Sources.";
                return;
            }
            Uri? url = path == null ? TvFeed.WebAddress(Endpoint.Text) : null;
            var bytes = await TvFeed.ReadAsync(url, path, guide, token);
            if (guide)
            {
                var parsed = await Task.Run(() => TvGuide.Parse(bytes, token), token);
                token.ThrowIfCancellationRequested();
                _library.Guide = parsed;
                ShowGuide();
                Message.Text = $"{parsed.Count:N0} programmes loaded. Times use this computer’s time zone.";
            }
            else
            {
                var channels = await Task.Run(() => TvFeed.Channels(bytes, url, token), token);
                token.ThrowIfCancellationRequested();
                _library.SetChannels(channels);
                _logos.Clear();
                SetFilters(null);
                Message.Text = "Double-click a channel to play. Load an XMLTV guide separately to see schedules.";
            }
            if (url != null) Endpoint.Clear();
        }
        catch (OperationCanceledException) { Message.Text = "Loading cancelled or timed out. Please try again."; }
        catch (InvalidDataException) { Message.Text = provider ? "No playable channels. Check your ISP access or change the TV feed in Media center → Sources." : guide ? "Use valid XMLTV or XMLTV.gz with start and stop times." :
            "Use a direct HTTP(S) M3U, M3U8 or JSON feed URL, or open a supported list file."; }
        catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or JsonException
            or XmlException or ArgumentException or FormatException or InvalidOperationException or NotSupportedException)
        {
            Message.Text = provider ? "AmaderFTP TV unavailable. Connect to your ISP network or check the URL in Media center → Sources."
                : "Could not load the feed. Check its format, size, direct URL and connection.";
        }
        finally { Amader.IsEnabled = Endpoint.IsEnabled = LoadList.IsEnabled = LoadGuide.IsEnabled = Browse.IsEnabled = true; }
    }

    private void LogosClick(object sender, RoutedEventArgs e)
    {
        _library.Logos = Logos.IsChecked == true;
        Refresh(Selection);
    }

    private async void LogoLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Image image || image.DataContext is not TvRow row) return;
        image.Source = null;
        if (!_library.Logos || row.Channel.Logo is not { } url || _closing.IsCancellationRequested) return;
        if (!_logos.TryGetValue(url, out var load))
        {
            if (_logos.Count >= 300) return;
            _logos.Add(url, load = LogoAsync(url));
        }
        var logo = await load;
        if (_library.Logos && logo != null && ReferenceEquals(image.DataContext, row))
        {
            image.Source = logo;
            if (image.Parent is Grid grid) grid.Children[0].Visibility = Visibility.Hidden;
        }
    }

    private async Task<BitmapImage?> LogoAsync(Uri url)
    {
        try
        {
            await _slots.WaitAsync(_closing.Token);
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
                limit.CancelAfter(TimeSpan.FromSeconds(8));
                var bytes = await TvFeed.DownloadAsync(url, 512 * 1024, limit.Token);
                if (bytes is not ([137, 80, 78, 71, ..] or [255, 216, 255, ..])) return null;
                using var stream = new MemoryStream(bytes, false);
                var logo = new BitmapImage();
                logo.BeginInit();
                logo.CacheOption = BitmapCacheOption.OnLoad;
                logo.DecodePixelWidth = 92;
                logo.DecodePixelHeight = 76;
                logo.StreamSource = stream;
                logo.EndInit();
                logo.Freeze();
                return logo;
            }
            finally { _slots.Release(); }
        }
        catch (Exception) { return null; } // A missing or broken logo never prevents playback.
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing.Cancel();
        _closing.Dispose();
        base.OnClosed(e);
    }
}
