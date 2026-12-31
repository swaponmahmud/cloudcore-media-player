using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private void ShowMusicLibrary()
    {
        if (_engine == null) return;
        string index = Path.Combine(PlayerData.Root, "music-library.json");
        var box = new DockPanel { Margin = new Thickness(20) };
        var dialog = new Window
        {
            Title = "Music library", Owner = this, Style = (Style)FindResource("BaseWindow"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Content = box,
            Width = Math.Min(860, SystemParameters.WorkArea.Width), MinWidth = 680,
            Height = Math.Min(590, SystemParameters.WorkArea.Height), MinHeight = 340
        };
        var header = new DockPanel { Margin = new Thickness(0,0,0,12) };
        DockPanel.SetDock(header, Dock.Top);
        box.Children.Add(header);
        var forget = MusicButton("Forget folder", null);
        var scan = MusicButton("Scan folder", null, true);
        var queue = MusicButton("From playlist", null);
        header.Children.Add(scan);
        header.Children.Add(queue);
        header.Children.Add(forget);
        var search = new TextBox { Background = (Brush)FindResource("Line"), Foreground = (Brush)FindResource("Ink"),
            CaretBrush = Accent, Padding = new Thickness(10,7,10,7), BorderBrush = Muted, ToolTip = "Search title, artist, album or genre" };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search songs");
        header.Children.Add(search);

        var filters = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0,0,0,12) };
        DockPanel.SetDock(filters, Dock.Top);
        box.Children.Add(filters);
        ComboBox Filter(string name)
        {
            var picker = new ComboBox { Margin = new Thickness(0,0,6,0), Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(picker, name);
            filters.Children.Add(picker);
            return picker;
        }
        var artist = Filter("Artist");
        var album = Filter("Album");
        var genre = Filter("Genre");
        var footer = new DockPanel { Margin = new Thickness(0,14,0,0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        box.Children.Add(footer);
        var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
        var view = new GridView { AllowsColumnReorder = true };
        foreach (var (name, size) in new[] { ("Title", 282), ("Artist", 180), ("Album", 183), ("Genre", 128) })
            view.Columns.Add(new GridViewColumn { Header = new TextBlock { Text = name, Foreground = Brushes.Black },
                DisplayMemberBinding = new Binding(name), Width = size });
        var tracks = new ListView { View = view, Background = (Brush)FindResource("Panel"), Foreground = (Brush)FindResource("Ink"),
            BorderBrush = (Brush)FindResource("Line"), SelectionMode = SelectionMode.Extended };
        var rowStyle = new Style(typeof(ListViewItem));
        rowStyle.Setters.Add(new Setter(ForegroundProperty, tracks.Foreground));
        rowStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(6,5,6,5)));
        rowStyle.Setters.Add(new Setter(ToolTipProperty, new Binding(nameof(Song.Path))));
        var selected = new Trigger { Property = ListViewItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(ForegroundProperty, Brushes.Black));
        selected.Setters.Add(new Setter(BackgroundProperty, Accent));
        rowStyle.Triggers.Add(selected);
        tracks.ItemContainerStyle = rowStyle;
        box.Children.Add(tracks);
        Song[] songs = [], matches = [];
        bool filtering = false;
        using var cancel = new CancellationTokenSource();
        dialog.Closed += (_, _) => cancel.Cancel();
        var play = MusicButton("Play selected", () => Enqueue(false, true), true);
        var all = MusicButton("Play all", () => Enqueue(true, true));
        var add = MusicButton("Add to playlist", () => Enqueue(false, false));
        foreach (var button in new[] { play, all, add })
        {
            DockPanel.SetDock(button, Dock.Right);
            footer.Children.Add(button);
        }
        footer.Children.Add(status);

        void Enqueue(bool everything, bool start)
        {
            var chosen = everything ? matches : tracks.SelectedItems.Cast<Song>().ToArray();
            string[] paths = chosen.Select(s => s.Path).Where(p => MediaFiles.IsLocalPath(p) && MediaFiles.IsAudioFile(p) && File.Exists(p)).ToArray();
            if (paths.Length == 0) { status.Text = "Select an available song."; return; }
            dialog.Close();
            Import(paths, start);
        }
        tracks.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(tracks, source) is ListViewItem)
                Enqueue(false, true);
        };
        tracks.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Enqueue(false, true); } };
        void FilterSongs()
        {
            if (filtering) return;
            string query = search.Text.Trim();
            bool Match(ComboBox picker, string value) => picker.SelectedIndex <= 0 ||
                value.Equals(picker.SelectedItem as string, StringComparison.OrdinalIgnoreCase);
            bool Contains(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);
            matches = songs.Where(s => Match(artist, s.Artist) && Match(album, s.Album) && Match(genre, s.Genre) &&
                (query == "" || Contains(s.Title) || Contains(s.Artist) || Contains(s.Album) || Contains(s.Genre))).ToArray();
            tracks.ItemsSource = matches;
            if (matches.Length > 0) tracks.SelectedIndex = 0;
            all.IsEnabled = play.IsEnabled = add.IsEnabled = matches.Length > 0;
            status.Text = songs.Length > 0 ? $"{matches.Length:N0} of {songs.Length:N0} songs" : "Scan a folder or load your playlist.";
        }
        foreach (var field in new[] { artist, album, genre }) field.SelectionChanged += (_, _) => FilterSongs();
        search.TextChanged += (_, _) => FilterSongs();
        void Display(Song[] items)
        {
            filtering = true;
            songs = items.OrderBy(s => s.Artist).ThenBy(s => s.Album).ThenBy(s => s.Number).ThenBy(s => s.Title).ToArray();
            void Set(ComboBox field, string label, Func<Song,string> key)
            {
                field.ItemsSource = songs.Select(key).Distinct(StringComparer.OrdinalIgnoreCase).Order().Prepend(label).ToArray();
                field.SelectedIndex = 0;
            }
            Set(artist, "All artists", s => s.Artist);
            Set(album, "All albums", s => s.Album);
            Set(genre, "All genres", s => s.Genre);
            search.Clear();
            filtering = false;
            forget.IsEnabled = !_testing && File.Exists(index);
            FilterSongs();
        }
        void Forget()
        {
            if (_testing) return;
            try { File.Delete(index); Display([]); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { status.Text = "Could not clear the saved index."; }
        }
        async void Load(IEnumerable<string> sources, bool persist)
        {
            if (_engine == null || !scan.IsEnabled) return;
            var token = cancel.Token;
            scan.IsEnabled = queue.IsEnabled = forget.IsEnabled = search.IsEnabled = filters.IsEnabled = false;
            play.IsEnabled = add.IsEnabled = all.IsEnabled = tracks.IsEnabled = false;
            status.Text = "Reading music tags…";
            var tags = _engine.OpenMusicTags();
            Song[]? result = null;
            var progress = new Progress<int>(n => { if (!scan.IsEnabled && !token.IsCancellationRequested) status.Text = $"Reading tags · {n:N0} songs"; });
            try
            {
                result = await Task.Run(() =>
                {
                    // Always release the retained engine on this worker, even if the
                    // UI closes before its await continuation can run.
                    using var reader = tags;
                    token.ThrowIfCancellationRequested();
                    var list = new List<Song>();
                    foreach (string path in sources.Where(MediaFiles.IsAudioFile).Distinct(StringComparer.OrdinalIgnoreCase).Take(10000))
                    {
                        token.ThrowIfCancellationRequested();
                        list.Add(reader.Read(path, token));
                        if (list.Count % 30 == 0) ((IProgress<int>)progress).Report(list.Count);
                    }
                    return list.ToArray();
                });
                if (token.IsCancellationRequested) return;
                if (persist && !_testing && !_prefs.PrivateMode)
                {
                    Directory.CreateDirectory(PlayerData.Root);
                    string pending = index + "." + Guid.NewGuid().ToString("N");
                    try
                    {
                        await using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                            await JsonSerializer.SerializeAsync(stream, result, cancellationToken: token);
                        token.ThrowIfCancellationRequested();
                        File.Move(pending, index, true);
                    }
                    finally { File.Delete(pending); }
                }
                Display(result);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                if (result != null) Display(result);
                else FilterSongs();
                status.Text = "Could not read the library or save its index.";
            }
            finally
            {
                scan.IsEnabled = queue.IsEnabled = search.IsEnabled = filters.IsEnabled = tracks.IsEnabled = true;
                forget.IsEnabled = !_testing && File.Exists(index);
            }
        }
        void ChooseFolder()
        {
            var choose = new OpenFolderDialog { Title = "Index a music folder and its subfolders (replaces the previous index)" };
            if (choose.ShowDialog(dialog) != true || !MediaFiles.IsLocalPath(choose.FolderName)) return;
            string directory = choose.FolderName;
            var token = cancel.Token;
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden };
            IEnumerable<string> Files()
            {
                foreach (var path in Directory.EnumerateFiles(directory, "*", options))
                {
                    token.ThrowIfCancellationRequested();
                    yield return path;
                }
            }
            Load(Files(), true);
        }
        void FromQueue() => Load(_items.Where(m => m.IsLocal && m.IsAudio).Select(m => m.Source).ToArray(), false);
        scan.Click += (_, _) => ChooseFolder();
        queue.Click += (_, _) => FromQueue();
        forget.Click += (_, _) => Forget();
        dialog.Loaded += (_, _) =>
        {
            Display([]);
            if (!_testing && !_prefs.PrivateMode && File.Exists(index))
            {
                try
                {
                    using var file = File.OpenRead(index);
                    if (file.Length <= 32 * 1024 * 1024 &&
                        JsonSerializer.Deserialize<Song[]>(file) is { Length: <= 10000 } saved &&
                        saved.All(song => song is { Path: not null, Title: not null, Artist: not null, Album: not null, Genre: not null }
                            && PlayerData.Local(song.Path) && MediaFiles.IsAudioFile(song.Path)))
                    { Display(saved); return; }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
            }
            if (_items.Any(m => m.IsLocal && m.IsAudio)) FromQueue();
        };
        dialog.ShowDialog();
    }
}
