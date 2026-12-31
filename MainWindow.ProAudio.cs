using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private bool _soundFallback;

    private void ConfigureSound(PlaybackEngine engine)
    {
        _soundFallback = false;
        if (_testing || !_prefs.ProSound.NeedsOutput || engine.EnableSound(_prefs.ProSound)) return;
        _soundFallback = true;
        _prefs.ProSound.Output = "";
        if (!engine.EnableSound(_prefs.ProSound)) _prefs.ProSound.Enabled = false;
        Notice("Audio device unavailable. Using Windows default audio.",6500);
    }

    private void ApplySound(SoundProfile next)
    {
        var before = _prefs.ProSound;
        _prefs.ProSound = next;
        _soundFallback = false;
        if (before.Output != next.Output || next.NeedsOutput != before.NeedsOutput)
        {
            DropIncoming();
            StopPulse();
            if (_active) ReloadPlayback(_rotation); else ReplaceVideoEngine(0);
        }
        else if (next.NeedsOutput)
        {
            _engine?.RefreshSound(next);
            _incoming?.RefreshSound(next);
        }
        SaveSession();
        Notice(_soundFallback ? "Device unavailable. Using Windows default audio." : "Audio settings saved.");
    }

    internal Window SoundDialog()
    {
        var s = _prefs.ProSound;
        var root = new StackPanel { Margin = new Thickness(23,18,23,22) };
        var dialog = Dialog("Pro audio  ·  31-band equalizer", root);
        dialog.Width = Math.Min(1080, SystemParameters.WorkArea.Width - 40);
        dialog.MaxHeight = SystemParameters.WorkArea.Height - 35;
        dialog.Content = new ScrollViewer { Content=root, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        root.Children.Add(new TextBlock { Text="Pro audio", FontSize=22, FontWeight=FontWeights.SemiBold });
        Hint(root, "Stereo output   ·   48 kHz   /   Adjust bands from −12 to +12 dB. Lower preamp if the output distorts.");
        var options = new WrapPanel { Margin = new Thickness(0,6,0,14) };
        root.Children.Add(options);
        CheckBox Check(string label, bool active)
        {
            var c = new CheckBox { Content=label, Foreground=dialog.Foreground, IsChecked=active, Margin=new Thickness(0,0,28,4) };
            options.Children.Add(c);
            return c;
        }
        var enabled = Check("Enable processing", s.Enabled);
        var night = Check("Night mode", s.Night);
        var speech = Check("Dialogue enhancement", s.Speech);
        night.Checked += (_,_) => enabled.IsChecked=true;
        speech.Checked += (_,_) => enabled.IsChecked=true;
        var bands = new UniformGrid { Rows=1, Columns=31, MinWidth=930 };
        var eq = new Slider[31];
        for (int i=0; i<eq.Length; i++)
        {
            double hz = SoundProfile.Centers[i];
            string label = hz < 1000 ? $"{hz:g}" : $"{hz/1000:g}k";
            var col = new StackPanel { Background = i%2 == 0 ? (Brush)FindResource("Line") : Brushes.Transparent };
            var slider = eq[i] = new Slider { Style=null, Orientation=Orientation.Vertical, Height=148, Width=24,
                Minimum=-12, Maximum=12, TickFrequency=1, IsSnapToTickEnabled=true, Value=s.Bands[i],
                ToolTip=$"{hz} Hz", IsMoveToPointEnabled=true, AutoToolTipPlacement=AutoToolTipPlacement.TopLeft };
            System.Windows.Automation.AutomationProperties.SetName(slider, $"{hz} Hz");
            var value = new TextBlock { TextAlignment=TextAlignment.Center, Foreground=Accent, FontSize=12, Margin=new Thickness(0,5,0,3) };
            void Label() => value.Text = slider.Value.ToString("+0;-0;0");
            Label();
            slider.ValueChanged += (_,_) => { Label(); enabled.IsChecked=true; };
            col.Children.Add(value);
            col.Children.Add(slider);
            col.Children.Add(new TextBlock { Text=label, FontSize=10.5, TextAlignment=TextAlignment.Center, Margin=new Thickness(0,4,0,6) });
            bands.Children.Add(col);
        }
        root.Children.Add(new ScrollViewer { Content=bands, HorizontalScrollBarVisibility=ScrollBarVisibility.Auto, VerticalScrollBarVisibility=ScrollBarVisibility.Disabled });
        var adjust = new UniformGrid { Columns=2, Margin=new Thickness(0,12,0,0) };
        root.Children.Add(adjust);
        Slider Row(string name, int value, int min=-12, int max=12)
        {
            var row = new DockPanel { Margin=new Thickness(0,4,12,4) };
            var label = new TextBlock { Width=145, FontSize=13, VerticalAlignment=VerticalAlignment.Center };
            row.Children.Add(label);
            var bar = new Slider { Minimum=min, Maximum=max, Value=value, TickFrequency=1, IsSnapToTickEnabled=true, IsMoveToPointEnabled=true };
            System.Windows.Automation.AutomationProperties.SetName(bar,name);
            void Display() => label.Text = name+"   "+bar.Value.ToString("+0;-0;0")+(max==100?"%":" dB");
            Display();
            bar.ValueChanged += (_,_) => { Display(); enabled.IsChecked=true; };
            row.Children.Add(bar);
            adjust.Children.Add(row);
            return bar;
        }
        var bass = Row("Bass boost", s.Bass);
        var treble = Row("Treble", s.Treble);
        var gain = Row("Preamp", s.Preamp, -18, 6);
        var pan = Row("Balance L / R", s.Balance,-100,100);
        Hint(root,"Output device   ·   Connect Bluetooth headphones or speakers in Windows before opening this panel.");
        var devices = WaveStereo.Devices().Keys.ToList();
        var list = new ComboBox { ItemsSource=devices.Select(d=>d==""?"Windows default":d).ToList(), SelectedIndex=Math.Max(0, devices.IndexOf(s.Output)),
            Padding=new Thickness(9,6,9,6), Foreground=Brushes.Black };
        root.Children.Add(list);
        Hint(root,"Switching devices or enabling stereo processing reloads playback. Live streams return to the live edge.");
        var actions = new WrapPanel { Margin=new Thickness(0,8,0,0) };
        root.Children.Add(actions);
        actions.Children.Add(MusicButton("Save & apply", () => {
            ApplySound(new SoundProfile { Output=devices[Math.Max(0,list.SelectedIndex)], Enabled=enabled.IsChecked==true,
                Night=night.IsChecked==true, Speech=speech.IsChecked==true, Bass=(int)bass.Value, Treble=(int)treble.Value,
                Balance=(int)pan.Value, Preamp=(int)gain.Value, Bands=eq.Select(x=>(int)x.Value).ToArray() });
            dialog.Close();
        },true));
        actions.Children.Add(MusicButton("Reset", () => {
            foreach (var b in eq) b.Value=0;
            bass.Value=treble.Value=gain.Value=pan.Value=0;
            night.IsChecked=speech.IsChecked=enabled.IsChecked=false;
            list.SelectedIndex=0;
        }));
        actions.Children.Add(MusicButton("Cancel", dialog.Close));
        return dialog;
    }

    private void ShowSound() => SoundDialog().ShowDialog();
}
