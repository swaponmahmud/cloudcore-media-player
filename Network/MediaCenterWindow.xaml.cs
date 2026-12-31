using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

public partial class MediaCenterWindow : Window
{
    private const int PageSize = 30;
    private readonly Func<MediaServers, string> _save;
    private readonly SemaphoreSlim _slots = new(4);
    private readonly Dictionary<Uri, Task<BitmapImage?>> _covers = [];
    private readonly List<PageState> _previous = [];
    private MediaServers _servers;
    private PageState? _view;
    private List<MovieCard> _filtered = [];
    private CancellationTokenSource? _request;
    private CancellationTokenSource _posterLoad = new();
    private bool _populating;
    private int _page;

    private sealed record PageState(Uri Source, bool Directory, string Name, List<MovieCard> Cards,
        string Query = "", int Category = 0, int Page = 0);
    internal MovieCard? Chosen { get; private set; }
    internal bool ShowTv { get; private set; }
    internal void SetPresence(string message) => Presence.Text = message;

    internal MediaCenterWindow(MediaServers servers, string status, Func<MediaServers, string> save, bool manual)
    {
        InitializeComponent();
        _servers = servers;
        _save = save;
        SetPresence(status);
        Empty.Text = "Choose Library to load the configured movie catalog.";
        Status.Text = "Select a title to open its files. Use Sources to change server addresses.";
        Categories.ItemsSource = new[] { "All categories" };
        Categories.SelectedIndex = 0;
        if (!manual) Loaded += async (_, _) => await LoadLibrary(false);
        Closed += (_, _) =>
        {
            _request?.Cancel();
            _posterLoad.Cancel();
            _posterLoad.Dispose();
        };
    }

    private void Live(object sender, RoutedEventArgs e) { ShowTv = true; Close(); }

    private void Populate(MediaServers data)
    {
        MovieUrl.Text = data.Movies;
        TvUrl.Text = data.Television;
        Detect.IsChecked = data.Detect;
    }

    private void EditSources(object sender, RoutedEventArgs e)
    {
        Populate(_servers);
        SettingsPanel.Visibility = SettingsPanel.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        if (SettingsPanel.IsVisible) MovieUrl.Focus();
    }

    private void ResetSources(object sender, RoutedEventArgs e) => Populate(new MediaServers());

    private void SaveSources(object sender, RoutedEventArgs e)
    {
        try
        {
            var next = new MediaServers(MediaServers.Endpoint(MovieUrl.Text).AbsoluteUri,
                MediaServers.Endpoint(TvUrl.Text).AbsoluteUri, Detect.IsChecked == true);
            _request?.Cancel();
            _servers = next;
            _previous.Clear();
            _view = null;
            Back.Visibility = Visibility.Collapsed;
            ApplyFilters(0);
            SettingsPanel.Visibility = Visibility.Collapsed;
            Status.Text = _save(next);
            Empty.Text = "Choose Library to load the configured movie catalog.";
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or UriFormatException)
        { Status.Text = "Enter valid HTTP or HTTPS addresses. Avoid embedded credentials, fragments and local device addresses."; }
    }

    private async void OpenLibrary(object sender, RoutedEventArgs e) => await LoadLibrary(false);
    private async void OpenDirectory(object sender, RoutedEventArgs e) => await LoadLibrary(true);
    private Task LoadLibrary(bool directory) => Visit(MediaServers.Endpoint(_servers.Movies),
        directory ? "Published servers" : "Movie library", directory, false);

    private async void Reload(object sender, RoutedEventArgs e)
    {
        if (_view is { } view) await Visit(view.Source, view.Name, view.Directory, false, true);
        else await LoadLibrary(false);
    }

    private async Task Visit(Uri source, string title, bool directory, bool enter, bool reload = false)
    {
        _request?.Cancel();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        _request = cts;
        Status.Text = "Loading " + title + "…";
        if (_view == null) Empty.Text = "Connecting to " + source.Host + "…";
        Action.IsEnabled = false;
        try
        {
            var cards = directory ? await ProviderCatalog.Directory(source, cts.Token) :
                await ProviderCatalog.Movies(source, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (enter && _view != null)
            {
                if (_previous.Count >= 6) _previous.RemoveAt(0);
                _previous.Add(_view with { Query = Search.Text, Category = Math.Max(0, Categories.SelectedIndex), Page = _page });
            }
            else if (!reload) _previous.Clear();
            Display(new PageState(source, directory, title, cards));
            Status.Text = directory ? "Choose a published server to browse its supported media links." :
                $"{cards.Count:N0} entries on {source.Host}   ·   Select a title and press Enter to open it.";
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or HttpRequestException or OperationCanceledException or JsonException or
                                     ArgumentException or NotSupportedException or InvalidOperationException or FormatException)
        {
            if (_request != cts || !IsVisible) return;
            var message = ex switch
            {
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.Forbidden } => "Access restricted. Connect to your provider's network.",
                InvalidDataException or JsonException => "No supported video links found. Try a public movie feed under Sources.",
                OperationCanceledException => "The server timed out. Try again.",
                _ => "Server unavailable. Check your ISP connection and the URL in Sources."
            };
            Status.Text = message;
            if (_view == null) Empty.Text = "Could not open " + source.Host;
        }
        finally
        {
            if (_request == cts)
            {
                _request = null;
                Action.IsEnabled = Movies.SelectedItem is MovieCard;
            }
        }
    }

    private void Display(PageState state)
    {
        _view = state;
        _populating = true;
        Categories.ItemsSource = new[] { "All categories" }.Concat(state.Cards.Select(c => c.Category)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)).ToList();
        Categories.SelectedIndex = state.Category;
        Search.Text = state.Query;
        Heading.Text = state.Name;
        Back.Visibility = _previous.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        _populating = false;
        ApplyFilters(state.Page);
    }

    private void GoBack(object sender, RoutedEventArgs e)
    {
        if (_previous.Count == 0) return;
        _request?.Cancel();
        var previous = _previous[^1];
        _previous.RemoveAt(_previous.Count - 1);
        Display(previous);
        Status.Text = $"{previous.Cards.Count:N0} entries on {previous.Source.Host}";
    }

    private void SearchChanged(object sender, TextChangedEventArgs e) => ApplyFilters(0);
    private void CategoryChanged(object sender, SelectionChangedEventArgs e) => ApplyFilters(0);
    private void ApplyFilters(int page)
    {
        if (_populating || !IsInitialized) return;
        string? group = Categories.SelectedIndex > 0 ? Categories.SelectedItem as string : null;
        string search = Search.Text.Trim();
        _filtered = _view?.Cards.Where(c => c.Matches(search, group)).ToList() ?? [];
        SetPage(page);
    }

    private void Earlier(object sender, RoutedEventArgs e) => SetPage(_page - 1);
    private void Later(object sender, RoutedEventArgs e) => SetPage(_page + 1);
    private void SetPage(int page)
    {
        _posterLoad.Cancel();
        _posterLoad.Dispose();
        _posterLoad = new();
        _covers.Clear();
        int pages = Math.Max(1, (_filtered.Count + PageSize - 1) / PageSize);
        _page = Math.Clamp(page, 0, pages - 1);
        Page.Text = $"{_page + 1} / {pages}    ·    {_filtered.Count:N0} results";
        Previous.IsEnabled = _page > 0;
        Next.IsEnabled = _page + 1 < pages;
        Movies.ItemsSource = _filtered.Skip(_page * PageSize).Take(PageSize).ToArray();
        if (Movies.Items.Count > 0)
        {
            Movies.SelectedIndex = 0;
            Movies.ScrollIntoView(Movies.SelectedItem);
        }
        Empty.Text = _filtered.Count > 0 ? "" : _view == null ? "Choose Library to load the catalog." : "No matches. Try another title or category.";
    }

    private void Selected(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        Action.Content = Movies.SelectedItem is MovieCard { Folder: true } ? "Open  ›" : "Play";
        Action.IsEnabled = _request == null && Movies.SelectedItem is MovieCard;
    }
    private void ActivateCard(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(Movies, element) is ListBoxItem)
            Play(sender, e);
    }
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; Play(sender, e); }
    }
    private async void Play(object sender, RoutedEventArgs e)
    {
        if (_request != null || Movies.SelectedItem is not MovieCard selected) return;
        if (selected.Folder) { await Visit(selected.Source, selected.Title, false, true); return; }
        Chosen = selected;
        Close();
    }

    private void CoverChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Image { IsLoaded: true }) LoadCover(sender, new RoutedEventArgs());
    }
    private async void LoadCover(object sender, RoutedEventArgs e)
    {
        if (sender is not Image image || !IsVisible) return;
        image.Source = null;
        if (image.DataContext is not MovieCard { Poster: { } url } card) return;
        if (!_covers.TryGetValue(url, out var pending)) _covers[url] = pending = ReadCover(url, _posterLoad.Token);
        var decoded = await pending;
        if (ReferenceEquals(image.DataContext, card) && decoded != null) image.Source = decoded;
    }

    private async Task<BitmapImage?> ReadCover(Uri url, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(14));
        try
        {
            await _slots.WaitAsync(timeout.Token).ConfigureAwait(false);
            try
            {
                var bytes = await TvFeed.DownloadAsync(url, 2 * 1024 * 1024, timeout.Token).ConfigureAwait(false);
                if (bytes is not ([137, 80, 78, 71, ..] or [255, 216, 255, ..] or [71, 73, 70, 56, ..])) return null;
                using var input = new MemoryStream(bytes, false);
                var cover = new BitmapImage();
                cover.BeginInit();
                cover.StreamSource = input;
                cover.CacheOption = BitmapCacheOption.OnLoad;
                cover.DecodePixelWidth = 242;
                cover.EndInit();
                cover.Freeze();
                return cover;
            }
            finally { _slots.Release(); }
        }
        catch (Exception) { return null; }
    }
}
