using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private readonly float[] _bands = new float[10];
    private Window Dialog(string title, StackPanel panel) => new()
    {
        Style = (Style)FindResource("BaseWindow"), Title = title, Owner = this,
        WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = 510,
        SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, Content = panel,
        ShowInTaskbar = false
    };
    private void OpenStream(object? sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog("Open stream", panel);
        panel.Children.Add(new TextBlock { Text = "Stream address", FontWeight = FontWeights.SemiBold, FontSize = 20 });
        var input = new TextBox
        {
            Background = (Brush)FindResource("Line"), Foreground = (Brush)FindResource("Ink"),
            CaretBrush = Accent, Padding = new Thickness(9), MaxLength = 8192,
            BorderBrush = Muted, Margin = new Thickness(0, 14, 0, 8)
        };
        panel.Children.Add(input);
        var help = new TextBlock { Text = "HTTP, HTTPS, HLS (.m3u8), RTSP or UDP", Foreground = Muted };
        panel.Children.Add(help);
        var play = new Button { Content = "Play stream", IsDefault = true, Style = (Style)FindResource("Action"),
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        play.Click += (_, _) =>
        {
            if (MediaFiles.TryStream(input.Text, out _)) dialog.DialogResult = true;
            else { help.Text = "Enter a valid stream URL including the protocol."; help.Foreground = Brushes.Salmon; }
        };
        panel.Children.Add(play);
        dialog.ContentRendered += (_, _) => input.Focus();
        if (dialog.ShowDialog() == true) Import([input.Text], true);
    }
    private void ShowEqualizer()
    {
        var panel = new StackPanel { Margin = new Thickness(24, 18, 24, 18) };
        var dialog = Dialog("Audio equalizer", panel);
        dialog.MaxHeight=SystemParameters.WorkArea.Height-32;
        dialog.Content=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var sliders = new List<Slider>();
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var enabled = new CheckBox { Content = "Equalizer", Foreground = (Brush)FindResource("Ink"),
            IsChecked = _eqEnabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,24,0) };
        enabled.Click += (_, _) => { _eqEnabled = enabled.IsChecked == true; ApplyEqualizer(); };
        toolbar.Children.Add(enabled);
        var presets = new ComboBox { ItemsSource = AudioProfile.Presets.Keys.Append("Custom").ToArray(), Height = 31,
            VerticalContentAlignment = VerticalAlignment.Center, SelectedItem =
                AudioProfile.Presets.FirstOrDefault(p => p.Value.SequenceEqual(_bands)).Key ?? "Custom" };
        System.Windows.Automation.AutomationProperties.SetName(presets, "Equalizer preset");
        toolbar.Children.Add(presets);
        panel.Children.Add(toolbar);
        bool loading = false;
        string[] labels = ["60 Hz", "170 Hz", "310 Hz", "600 Hz", "1 kHz", "3 kHz", "6 kHz", "12 kHz", "14 kHz", "16 kHz"];
        int band = 0;
        foreach (string label in labels)
        {
            int i = band++;
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(new TextBlock { Text = label, Width = 63 });
            var number = new TextBlock { Text = $"{_bands[i]:+0;-0;0} dB", Width = 58, TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(number, Dock.Right);
            row.Children.Add(number);
            var slider = new Slider { Minimum = -12, Maximum = 12, Value = _bands[i], IsSnapToTickEnabled = true, TickFrequency = 1 };
            System.Windows.Automation.AutomationProperties.SetName(slider, label);
            slider.ValueChanged += (_, _) =>
            {
                _bands[i] = (float)slider.Value;
                number.Text = $"{_bands[i]:+0;-0;0} dB";
                if (loading) return;
                presets.SelectedItem = "Custom";
                enabled.IsChecked = true;
                _eqEnabled = true;
                ApplyEqualizer();
            };
            row.Children.Add(slider);
            sliders.Add(slider);
            panel.Children.Add(row);
        }
        void ChoosePreset(string name)
        {
            if (!AudioProfile.Presets.TryGetValue(name, out var values)) return;
            loading = true;
            presets.SelectedItem = name;
            for (int i = 0; i < sliders.Count; i++) sliders[i].Value = values[i];
            loading = false;
            enabled.IsChecked = true;
            _eqEnabled = true;
            _preamp = 0;
            ApplyEqualizer();
        }
        presets.SelectionChanged += (_, _) => { if (!loading && presets.SelectedItem is string name) ChoosePreset(name); };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,18,0,0) };
        var bass = new Button { Content = "Bass boost", Style = (Style)FindResource("Secondary") };
        bass.Click += (_, _) => ChoosePreset("Bass boost");
        var reset = new Button { Content = "Reset", Margin = new Thickness(10,0,10,0) };
        reset.Click += (_, _) => ChoosePreset("Flat");
        var done = new Button { Content = "Done", IsCancel = true, Style = (Style)FindResource("Action") };
        var share=new WrapPanel { Margin=new Thickness(0,10,0,0) };
        PresetButtons(dialog,share,EqualizerPreset.Classic,
            ()=>new(EqualizerPreset.Classic,_eqEnabled,_bands.ToArray(),_preamp), p=>{
                loading=true;
                for(int i=0;i<sliders.Count;i++) sliders[i].Value=p.Bands[i];
                p.Bands.CopyTo(_bands,0);
                presets.SelectedItem="Custom";
                enabled.IsChecked=_eqEnabled=p.Enabled;
                _preamp=p.Preamp;
                loading=false;
                ApplyEqualizer();
            });
        panel.Children.Add(share);
        actions.Children.Add(bass);
        actions.Children.Add(reset);
        actions.Children.Add(done);
        panel.Children.Add(actions);
        dialog.ShowDialog();
    }
}
