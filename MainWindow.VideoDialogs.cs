using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Data.Sqlite;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private Button VideoButton(string title, Action action, bool primary = false)
    {
        var button = new Button { Content = title, Margin = new Thickness(0, 12, 8, 0),
            Style = (Style)FindResource(primary ? "Action" : "Secondary") };
        button.Click += (_, _) => action();
        return button;
    }

    private void ShowPictureAdjustments()
    {
        if (_engine == null) return;
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog("Zoom and color", panel);
        var sliders = new List<Slider>();
        void SliderRow(string name, double current, double max, Action<float> set, bool zoom = false)
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            row.Children.Add(new TextBlock { Text = name, Width = 102 });
            var value = new TextBlock { Width = 60, Foreground = Accent, TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            var slider = new Slider { Minimum = 0, Maximum = zoom ? Math.Max(max, Math.Ceiling(current * 100)) : max, IsSnapToTickEnabled = true,
                TickFrequency = zoom ? 25 : 1, Value = Math.Round(current * 100) };
            System.Windows.Automation.AutomationProperties.SetName(slider, name);
            void Label() => value.Text = zoom && slider.Value == 0 ? "Fit" : $"{slider.Value:0}%";
            Label();
            slider.ValueChanged += (_, _) =>
            {
                Label();
                set((float)slider.Value / 100);
                if (zoom) _engine?.Zoom(_zoom);
                else _engine?.AdjustPicture(_brightness, _contrast, _saturation);
            };
            sliders.Add(slider);
            row.Children.Add(slider);
            panel.Children.Add(row);
        }
        SliderRow("Zoom", _zoom, 400, z => _zoom = z, true);
        panel.Children.Add(new TextBlock { Text = "Fit adjusts to the window. 100% shows the original pixel size.",
            Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap });
        SliderRow("Brightness", _brightness, 200, b => { _brightness = b; ShowBrightness(); });
        SliderRow("Contrast", _contrast, 200, c => _contrast = c);
        SliderRow("Saturation", _saturation, 300, s => _saturation = s);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(VideoButton("Reset", () =>
        {
            sliders[0].Value = 0;
            foreach (var s in sliders.Skip(1)) s.Value = 100;
        }));
        buttons.Children.Add(VideoButton("Done", dialog.Close, true));
        panel.Children.Add(buttons);
        dialog.ShowDialog();
    }

    private VideoBookmarks? _bookmarks;
    private void ShowBookmarks()
    {
        if (Current is not { IsLocal: true } item || _engine?.Seekable != true) return;
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog("Bookmarks", panel);
        var info = new TextBlock { Text = item.Title, FontSize = 16, TextTrimming = TextTrimming.CharacterEllipsis };
        var list = new ListBox { Background = (Brush)FindResource("Panel"), Foreground = (Brush)FindResource("Ink"),
            BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(0, 16, 0, 6), Height = 205 };
        var hint = new TextBlock { Text = "Add the current time or double-click a saved time to play it.", Foreground = Muted,
            TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        panel.Children.Add(info);
        panel.Children.Add(list);
        panel.Children.Add(hint);
        void Refresh(bool? add)
        {
            if (Current != item || _engine == null) { dialog.Close(); return; }
            try
            {
                _bookmarks ??= new VideoBookmarks(_testing ? null : PlayerData.Root);
                long time = add == true ? _engine.Time : list.SelectedItem is ListBoxItem { Tag: long stamp } ? stamp : -1;
                if (add.HasValue && time >= 0) _bookmarks.Set(item.Source, time, add.Value);
                list.Items.Clear();
                foreach (long ms in _bookmarks.Read(item.Source))
                {
                    var entry = new ListBoxItem { Tag = ms, Content = $"{Clock(ms)}.{ms % 1000:000}",
                        Padding = new Thickness(8, 5, 8, 5) };
                    list.Items.Add(entry);
                    if (ms == time) list.SelectedItem = entry;
                }
                if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
            {
                hint.Text = "Bookmarks are unavailable. Check the player profile folder.";
            }
        }
        void Jump()
        {
            if (Current != item || list.SelectedItem is not ListBoxItem { Tag: long stamp }) return;
            _engine?.Seek(stamp);
            dialog.Close();
        }
        list.MouseDoubleClick += (_, _) => Jump();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(VideoButton("Add now", () => Refresh(true), true));
        buttons.Children.Add(VideoButton("Go to", Jump));
        buttons.Children.Add(VideoButton("Remove", () => Refresh(false)));
        panel.Children.Add(buttons);
        Refresh(null);
        dialog.ShowDialog();
    }

    private void ShowMediaProperties()
    {
        if (_engine == null || Current is not { } item) return;
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog("Media properties", panel);
        var details = new StackPanel();
        panel.Children.Add(new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Min(420, SystemParameters.WorkArea.Height * .6) });
        void Row(string title, string detail)
        {
            details.Children.Add(new TextBlock { Text = title, Foreground = Accent, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 9, 0, 2) });
            details.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap });
        }
        if (PlayingVideo && _engine.FrameSize is { Width: >0, Height: >0 } size)
        {
            var tier=UhdTier(size.Width,size.Height);
            Row("Playback", $"{size.Width} × {size.Height}" + (tier==0 ? "" :
                $"  ·  {tier}K  ·  Priority {(_prefs.UhdPriority ? "on" : "off")}") +
                "  ·  Requested decoder  " + _prefs.Decoder);
        }
        Row(item.IsLocal ? "File" : "Stream", item.IsLocal ? item.Source : new Uri(item.Source).Host);
        long length = _engine.Length;
        string duration = length > 0 ? Clock(length) : "Live or unknown duration";
        if (item.IsLocal)
        {
            try
            {
                long bytes = new FileInfo(item.Source).Length;
                duration += $"  ·  {bytes / 1048576d:0.##} MiB";
                if (length > 0) duration += $"  ·  {8d * bytes / length:N0} kb/s average";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Row("Duration and size", duration);
        foreach (var stream in _engine.StreamInfo())
        {
            string bitrate = stream.Bitrate > 0 ? $"{stream.Bitrate / 1000d:N0} kb/s" : "";
            Row(stream.Kind, string.Join("  ·  ", new[] { stream.Codec, stream.Format, bitrate }.Where(x => x.Length > 0)));
        }
        panel.Children.Add(VideoButton("Close", dialog.Close, true));
        dialog.ShowDialog();
    }
}
