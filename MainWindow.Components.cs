using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private readonly ComponentStore _componentStore = new(PlayerData.Root, ComponentSource.Shared);
    private ComponentSpec[] _componentCatalog = ComponentCatalog.Defaults;
    private ComponentProgress _componentStatus = new("Select a component to install or manage.");
    private CancellationTokenSource? _componentJob;
    private Func<Task>? _retryComponents;
    private event Action? ComponentChanged;

    private string ComponentPath(ComponentSpec item) => item.Id switch
    {
        "ffmpeg" => _prefs.Ffmpeg, "whisper" => _prefs.Whisper, "tiny" => _prefs.Model,
        "noise" => _studioModel, _ => _studioUpscaler
    };

    private bool UsesComponent(ComponentSpec item) =>
        string.Equals(ComponentPath(item), _componentStore.Entry(item), StringComparison.OrdinalIgnoreCase);

    private void SelectComponent(ComponentSpec item, bool remove = false)
    {
        if (remove && !UsesComponent(item)) return;
        string value = remove ? "" : _componentStore.Entry(item);
        switch (item.Id)
        {
            case "ffmpeg": _prefs.Ffmpeg = value; break;
            case "whisper": _prefs.Whisper = value; break;
            case "tiny": _prefs.Model = value; break;
            case "noise": _studioModel = value; return;
            case "upscale": _studioUpscaler = value; return;
        }
        if (!_testing && !_prefs.Save()) throw new InvalidDataException("Could not save the component path. Check profile permissions.");
    }

    private void ComponentsReady()
    {
        if (_testing || App.IsVerification) return;
        try
        {
            foreach (var item in _componentCatalog.Where(x => x.Id is "noise" or "upscale"))
                if (_componentStore.Read(item) is not null) SelectComponent(item);
            if (!_prefs.PrivateMode && _componentStore.AutoUpdates)
                _ = RunComponents(update: true, background: true);
        }
        catch (Exception ex) when (ComponentFailure(ex))
        {
            _componentStatus = new(ComponentError(ex));
        }
    }

    private void ComponentsClosing() => _componentJob?.Cancel();

    private static bool ComponentFailure(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException
        or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or BadImageFormatException
        or System.Net.Http.HttpRequestException or OperationCanceledException or ArgumentException or NotSupportedException;

    private static string ComponentError(Exception ex) => ex switch
    {
        OperationCanceledException => "The download timed out. Check your connection and retry.",
        System.Net.Http.HttpRequestException => "Could not reach the download service. Check your connection and retry.",
        InvalidDataException => ex.Message,
        IOException or UnauthorizedAccessException => "Check free space and permissions. Close any tools in use and retry.",
        _ => "Cannot verify this component or its catalog. Check for a CC Player update."
    };

    private void ComponentReport(ComponentProgress status)
    {
        _componentStatus = status;
        ComponentChanged?.Invoke();
    }

    private async Task RunComponents(ComponentSpec[]? selection = null, bool update = false,
        bool remove = false, bool background = false)
    {
        if (_componentJob != null || _lifetime.IsCancellationRequested) return;
        using var job = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _componentJob = job;
        _retryComponents = null;
        Func<Task>? retry = remove ? null : () => RunComponents(selection, update);
        var progress = new Progress<ComponentProgress>(status =>
        {
            if (_componentJob == job && !job.IsCancellationRequested) ComponentReport(status);
        });
        ComponentReport(new(update ? "Checking approved releases…" : "Checking components…"));
        int completed = 0;
        string active = "";
        try
        {
            if (update)
            {
                var installed = _componentCatalog.Where(x => _componentStore.Read(x) != null).Select(x => x.Id).ToArray();
                if (background && installed.Length == 0)
                {
                    ComponentReport(new("Install a component to begin using automatic updates."));
                    return;
                }
                _componentCatalog = await ComponentSource.Shared.LatestAsync(job.Token);
                selection = _componentCatalog.Where(x => installed.Contains(x.Id)).ToArray();
            }
            foreach (var item in selection ?? [])
            {
                job.Token.ThrowIfCancellationRequested();
                if (background && _prefs.PrivateMode) throw new OperationCanceledException();
                active = item.Name + " · ";
                var saved = _componentStore.Read(item);
                if (remove)
                {
                    ComponentReport(new("Removing " + item.Name));
                    await Task.Run(() => _componentStore.RemoveAsync(item, job.Token), job.Token);
                    SelectComponent(item, remove: true);
                }
                else
                {
                    if (saved != null && !ComponentCatalog.Newer(item.Version, saved.Version)) continue;
                    await Task.Run(() => _componentStore.InstallAsync(item, progress, job.Token), job.Token);
                    if (!background && (string.IsNullOrWhiteSpace(ComponentPath(item)) || UsesComponent(item)))
                        SelectComponent(item);
                }
                completed++;
            }
            ComponentReport(new(remove ? "Component removed. Other files were preserved." :
                completed == 0 ? "All selected components are up to date." :
                $"{completed} component(s) installed. Choose Use installed to replace an existing custom path."));
            if (background && completed > 0) Notice("Component updates installed.");
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested || background && _prefs.PrivateMode)
        {
            _retryComponents = retry;
            ComponentReport(new("Cancelled. Completed installations are still available."));
        }
        catch (Exception ex) when (ComponentFailure(ex))
        {
            _retryComponents = retry;
            ComponentReport(new(active + ComponentError(ex)));
            if (background) Notice("Check Component Manager for an update issue.");
        }
        finally
        {
            _componentJob = null;
            ComponentChanged?.Invoke();
        }
    }

    private void ShowComponents()
    {
        var panel = new StackPanel { Margin = new Thickness(22, 10, 22, 22) };
        var win = CaptionDialog(this, "Component Manager", panel);
        var heading = StudioLabel(panel, "Optional tools and AI models");
        heading.FontSize = 20;
        heading.FontWeight = FontWeights.SemiBold;
        StudioLabel(panel, "Install essentials adds FFmpeg, Whisper CLI, the multilingual Tiny model and RNNoise. " +
            "Downloads come from GitHub and Hugging Face. Existing custom paths stay selected.");
        var row = new WrapPanel { Margin = new Thickness(-8, 8, 0, 4) };
        panel.Children.Add(row);
        var essentials = StudioButton(row, "Install essentials", () =>
            _ = RunComponents(_componentCatalog.Where(i => i.Id != "upscale").ToArray()), true);
        var update = StudioButton(row, "Check & update", () => _ = RunComponents(update: true));
        var overview = StudioLabel(panel, "");
        overview.Foreground = Muted;
        var selector = StudioChoices(panel, _componentCatalog.Select(i => i.Name).ToArray());
        var details = StudioLabel(panel, "");
        var choices = new WrapPanel { Margin = new Thickness(-8, 4, 0, 0) };
        panel.Children.Add(choices);
        ComponentSpec Selected() => _componentCatalog[Math.Max(0, selector.SelectedIndex)];
        var install = StudioButton(choices, "Install", () => _ = RunComponents([Selected()]), true);
        var use = StudioButton(choices, "Use installed", () =>
        {
            var item = Selected();
            if (!string.IsNullOrWhiteSpace(ComponentPath(item)) &&
                MessageBox.Show(win, "Switch from your custom selection to the installed copy? Your custom files will be kept.",
                    win.Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                if (_componentStore.Read(item) == null) throw new InvalidDataException("Install this component first.");
                SelectComponent(item);
                ComponentReport(new(item.Name + " selected."));
            }
            catch (Exception ex) when (ComponentFailure(ex)) { ComponentReport(new(ComponentError(ex))); }
        });
        var remove = StudioButton(choices, "Remove", () =>
        {
            var item = Selected();
            if (MessageBox.Show(win, $"Remove the managed copy of {item.Name} from this profile?",
                win.Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                _ = RunComponents([item], remove: true);
        });
        var automatic = new CheckBox { Content = "Update installed components automatically on startup",
            Foreground = win.Foreground, Margin = new Thickness(0, 16, 0, 4) };
        panel.Children.Add(automatic);
        automatic.Click += (_, _) =>
        {
            try
            {
                _componentStore.AutoUpdates = automatic.IsChecked == true;
                ComponentReport(new(automatic.IsChecked == true ?
                    "Automatic updates enabled outside private mode." : "Automatic updates disabled."));
            }
            catch (Exception ex) when (ComponentFailure(ex)) { ComponentReport(new(ComponentError(ex))); }
        };
        var status = StudioLabel(panel, "");
        var progress = new ProgressBar { Height = 6, Foreground = Accent, Maximum = 1, Margin = new Thickness(0, 4, 0, 10) };
        panel.Children.Add(progress);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(actions);
        var retry = StudioButton(actions, "Retry", () => _ = _retryComponents?.Invoke());
        var stop = StudioButton(actions, "Cancel", () =>
        {
            if (_componentJob == null) win.Close();
            else _componentJob.Cancel();
        });

        void Refresh()
        {
            bool busy = _componentJob != null;
            var state = _componentStatus;
            status.Text = state.Message + (state.Total > 0 ? $"  ·  {state.Bytes / 1e6:F1} / {state.Total / 1e6:F1} MB" : "");
            stop.Content = busy ? "Cancel" : "Close";
            retry.Visibility = !busy && _retryComponents != null ? Visibility.Visible : Visibility.Collapsed;
            progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            progress.IsIndeterminate = busy && state.Total == 0;
            progress.Value = state.Total == 0 ? 0 : (double)state.Bytes / state.Total;
            automatic.IsEnabled = selector.IsEnabled = update.IsEnabled = essentials.IsEnabled = !busy;
            use.IsEnabled = remove.IsEnabled = install.IsEnabled = false;
            if (busy) return;
            try
            {
                automatic.IsChecked = _componentStore.AutoUpdates;
                var item = Selected();
                var saved = _componentStore.Read(item);
                var missing = _componentCatalog.Where(i => i.Id != "upscale" && _componentStore.Read(i) == null).ToList();
                overview.Text = missing.Count == 0 ? "Essentials installed" :
                    $"Essentials · {missing.Count} missing · {missing.Sum(i => i.Size) / 1e6:F1} MB to download";
                essentials.IsEnabled = missing.Count > 0;
                string title = saved == null ? "Available" : $"Installed {saved.Version}" + (UsesComponent(item) ? " · In use" : "");
                details.Text = $"{title}\n{item.Name} {item.Version}  ·  {item.Size / 1e6:F1} MB  ·  {new Uri(item.Url).IdnHost}\n" +
                    (item.Id switch
                    {
                        "ffmpeg" => "Media conversion, audio effects and speech preparation.",
                        "whisper" => "Local speech recognition. Requires FFmpeg and a Whisper model.",
                        "tiny" => "Local multilingual transcription. Requires FFmpeg and Whisper CLI.",
                        "noise" => "Local neural noise reduction and voice enhancement. Requires FFmpeg.",
                        _ => "2× animation upscaling. Requires FFmpeg and a Vulkan GPU."
                    });
                details.ToolTip = item.Url + "\nSHA-256  " + item.Sha256;
                install.IsEnabled = saved == null || ComponentCatalog.Newer(item.Version, saved.Version);
                install.Content = saved == null ? "Install" : "Update";
                use.IsEnabled = saved != null && !UsesComponent(item);
                remove.IsEnabled = saved != null;
            }
            catch (Exception ex) when (ComponentFailure(ex)) { status.Text = ComponentError(ex); }
        }
        selector.SelectionChanged += (_, _) => Refresh();
        win.Closing += (_, e) => { if (_componentJob != null) { e.Cancel = true; _componentJob.Cancel(); } };
        ComponentChanged += Refresh;
        try { Refresh(); win.ShowDialog(); }
        finally { ComponentChanged -= Refresh; }
    }
}
