using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using System.Windows.Shell;

namespace CloudCoreMediaPlayer;

/// <summary>Portrait music controls in the original 360 by 640 coordinate space.</summary>
internal sealed class PowerDeck : Canvas
{
    private readonly Action<string, double> _send;
    private readonly Dictionary<string, int> _ratings = new(StringComparer.Ordinal);
    private readonly List<Path> _stars = [];
    private readonly List<Border> _bars = [];
    private readonly TextBlock _rate, _bits, _track, _title, _time, _duration, _next, _play, _softPlay, _speaker, _repeat, _shuffle;
    private readonly Action<double> _volume, _seek;
    private readonly Brush _cyan = Paint("#73EDFF"), _muted = Paint("#B8B5CC");
    private bool _available, _playing;
    private string _key = "";
    private Image _art = null!;
    private int _phase;

    private static Color ColorOf(string color) => (Color)ColorConverter.ConvertFromString(color);
    private static Brush Paint(string color)
    {
        var b = new SolidColorBrush(ColorOf(color));
        b.Freeze();
        return b;
    }

    private static Brush Gradient(bool horizontal, params string[] colors)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = horizontal ? new Point(1, 0) : new Point(0, 1) };
        for (int i = 0; i < colors.Length; i++)
            brush.GradientStops.Add(new GradientStop(ColorOf(colors[i]), i / (colors.Length - 1d)));
        brush.Freeze();
        return brush;
    }

    private T Put<T>(T element, double x, double y, double width, double height) where T : FrameworkElement
    {
        SetLeft(element, x);
        SetTop(element, y);
        element.Width = width;
        element.Height = height;
        element.IsHitTestVisible = false;
        Children.Add(element);
        return element;
    }

    private Border Box(double x, double y, double w, double h, double radius, Brush fill, string? stroke = null)
    {
        return Put(new Border
        {
            Background = fill, CornerRadius = new CornerRadius(radius),
            BorderBrush = stroke == null ? null : Paint(stroke), BorderThickness = new Thickness(stroke == null ? 0 : 1)
        }, x, y, w, h);
    }

    private TextBlock Label(double x, double centerY, double w, string text, double size = 16,
        string color = "#F6F6F2", bool bold = false, bool centered = false, string font = "Segoe UI")
    {
        var item = new TextBlock
        {
            Text = text, FontFamily = new FontFamily(font), FontSize = size, Foreground = Paint(color),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextAlignment = centered ? TextAlignment.Center : TextAlignment.Left,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
        };
        return Put(item, x, centerY - size * .69, w, size * 1.55);
    }

    private TextBlock Glyph(double cx, double cy, string glyph, double size, string tint)
        => Label(cx - size, cy + size * .16, size * 2, glyph, size, tint, false, true, "Segoe MDL2 Assets");

    private void Glow(double cx, double cy, double width, double height, string tone, double angle = 0)
    {
        Color light = ColorOf(tone);
        var shade = new RadialGradientBrush(light, Color.FromArgb(0, light.R, light.G, light.B));
        shade.Freeze();
        var halo = Put(new Ellipse { Fill = shade }, cx - width / 2, cy - height / 2, width, height);
        if (angle != 0)
        {
            halo.RenderTransformOrigin = new Point(.5, .5);
            halo.RenderTransform = new RotateTransform(angle);
        }
    }

    private void BackgroundLights()
    {
        Background = Gradient(false, "#001432", "#020912", "#080A05", "#120E00", "#070508", "#171327");
        Glow(94, -7, 340, 205, "#C405A8C0");
        Glow(16, 112, 310, 448, "#7B002955");
        Glow(297, 0, 273, 259, "#88370935");
        Glow(120, 45, 23, 23, "#AA11B9DB");
        Glow(101, 5, 20, 22, "#DD33DAD8");
        Glow(57, 16, 9, 9, "#6616C8E2");
        Glow(-29, 322, 526, 406, "#804C4103");
        Glow(80, 244, 401, 131, "#9A831438", 48);
        Glow(57, 262, 289, 116, "#75696D08", 42);
        Glow(150, 295, 267, 83, "#975D9C13", 43);
        Glow(185, 331, 223, 60, "#8D4F9416", 50);
        Glow(276, 341, 230, 110, "#8A168D70", 38);
        Glow(272, 349, 99, 37, "#8833E2E3", 41);
        Glow(347, 404, 180, 56, "#A6921467", 44);
        Glow(73, 617, 370, 204, "#55464400");
        Glow(320, 661, 316, 265, "#5B162AB0");
        Glow(325, 611, 120, 59, "#503249B3", -35);
        Glow(184, 205, 160, 165, "#32309A8C");
    }

    // Only the interactive regions opt out of the native title drag area.
    private void Hit(double x, double y, double w, double h, string tip, Action click)
    {
        var surface = new FrameworkElementFactory(typeof(Border));
        surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(Math.Min(w, h) * .18));
        surface.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Background))
        {
            RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent
        });
        var button = Put(new Button
        {
            Style = null, Template = new ControlTemplate(typeof(Button)) { VisualTree = surface },
            Focusable = true, Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = tip
        }, x, y, w, h);
        button.IsHitTestVisible = true;
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        AutomationProperties.SetName(button, tip);
        var hover = Paint("#1DFFFFFF");
        button.MouseEnter += (_, _) => button.Background = hover;
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        button.GotKeyboardFocus += (_, _) => button.Background = hover;
        button.LostKeyboardFocus += (_, _) => button.Background = Brushes.Transparent;
        button.Click += (_, _) => click();
    }

    private void Hit(double x, double y, double w, double h, string tip, string command)
        => Hit(x, y, w, h, tip, () => _send(command, 0));

    private Action<double> Meter(double x, double y, double w, bool volume)
    {
        var thumbSize = volume ? 16 : 19;
        Box(x - 1, y - 7, w + 2, 14, 5, Paint("#AA070713"), "#9ABEBDB2");
        Brush fill = volume ? Gradient(true, "#FF9100", "#EF453A", "#D32763") : Gradient(true, "#EBD21E", "#FFEA5A");
        var level = Box(x + 1, y - 5, 0, 10, 3, fill);
        for (int i = 5; i < w - 2; i += 5) Box(x + i, y - 5, 1, 10, 0, Paint("#29000000"));
        Box(x + 1, y - 5, w - 2, 10, 3, Gradient(false, "#26FFFFFF", "#00000000", "#38000000"));
        var handle = Box(x, y - thumbSize / 2d, thumbSize, thumbSize, thumbSize / 2d,
            Gradient(false, "#FFFFFF", "#D4D6D5", "#838280", "#C9C9C3"), "#EADDDC");
        var pad = Box(x - 6, y - 15, w + 12, 30, 5, Brushes.Transparent);
        pad.IsHitTestVisible = true;
        pad.Cursor = Cursors.Hand;
        pad.ToolTip = volume ? "Volume" : "Seek";
        pad.Focusable = true;
        AutomationProperties.SetName(pad, (string)pad.ToolTip);
        WindowChrome.SetIsHitTestVisibleInChrome(pad, true);
        string verb = volume ? "volume" : "seek";
        double current = 0;
        void Show(double value)
        {
            current = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
            level.Width = (w - 2) * current;
            SetLeft(handle, x + (w - thumbSize) * current);
        }
        void Read(MouseEventArgs e)
        {
            Show((e.GetPosition(this).X - x) / w);
            if (volume) _send(verb, current);
            e.Handled = true;
        }
        pad.MouseLeftButtonDown += (_, e) =>
        {
            if (!volume && !_available) return;
            pad.CaptureMouse();
            Read(e);
        };
        pad.MouseMove += (_, e) => { if (pad.IsMouseCaptured) Read(e); };
        pad.MouseLeftButtonUp += (_, e) =>
        {
            if (!pad.IsMouseCaptured) return;
            Read(e);
            pad.ReleaseMouseCapture();
            if (!volume) _send(verb, current);
        };
        return v => { if (!pad.IsMouseCaptured) Show(v); };
    }

    private void Cover()
    {
        Box(26, 166, 102, 102, 3, Gradient(false, "#101826", "#02182A", "#280316"), "#BCB4BF");
        Glow(55, 230, 58, 63, "#76512126");
        Glow(92, 218, 60, 90, "#66460254");
        var title = Label(23, 207, 94, "power", 24, "#F19742", true, true, "Trebuchet MS");
        title.Foreground = Gradient(true, "#FFF77D", "#FF9175", "#FC5195");
        var sub = Label(44, 222, 89, "mp3", 23, "#F1668F", true, true, "Trebuchet MS");
        sub.Foreground = title.Foreground;
        foreach (var t in new[] { title, sub })
        {
            t.RenderTransformOrigin = new Point(.5, .5);
            t.RenderTransform = new RotateTransform(-46);
        }
        _art=Put(new Image { Stretch=Stretch.UniformToFill },27,167,100,100);
        Hit(25, 165, 104, 104, "Open audio or video", "open");
    }

    private void Ratings()
    {
        var shape = Geometry.Parse("M10,0 L13,6.9 L20,7.9 L14.8,13 L16,20 L10,16.5 L4,20 L5.3,13 L0,7.9 L7,6.9 Z");
        for (int i = 0; i < 5; i++)
        {
            int rating = i + 1;
            _stars.Add(Put(new Path { Data = shape, Stroke = Paint("#FFFDF1"), StrokeThickness = 1.7,
                StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Fill }, 161 + 25 * i, 250, 21.5, 21.5));
            Hit(159 + 25 * i, 243, 25, 33, $"Rate {rating} of 5 for this session", () =>
            {
                if (_key == "") return;
                _ratings[_key] = _ratings.GetValueOrDefault(_key) == rating ? 0 : rating;
                ShowRating();
            });
        }
        Box(289, 250, 22, 22, 11, Brushes.Transparent, "#FFFAEC");
        for (int i = 0; i < 2; i++) Box(296 + i * 6, 256, 2, 4, 1, Brushes.White);
        Box(296, 264, 8, 1.5, 1, Brushes.White);
        Hit(286, 244, 30, 30, "Clear rating", () => { _ratings.Remove(_key); ShowRating(); });
    }

    private void ShowRating()
    {
        int stars = _ratings.GetValueOrDefault(_key);
        for (int i = 0; i < _stars.Count; i++)
            _stars[i].Fill = i < stars ? Paint("#FFD847") : Brushes.Transparent;
    }

    private void SideKey(double x, bool playlist)
    {
        Box(x, 389, 44, 61, 10, Paint("#1CFFFFFF"), "#E1DBCD");
        Label(x + 6, 403, 34, playlist ? "PL" : "EQ", 15);
        if (playlist)
        {
            for (int i = 0; i < 6; i++)
            {
                Box(x + 7, 415 + 5 * i, 4, 1.7, .7, Paint("#EBEBDE"));
                Box(x + 14, 415 + 5 * i, 23, 1.7, .7, Paint("#EBEBDE"));
            }
        }
        else
        {
            int[] bars = [15, 24, 17, 12, 20, 26, 16];
            for (int i = 0; i < bars.Length; i++)
                Box(x + 7 + i * 5, 440 - bars[i], 1.6, bars[i], .6, Paint("#EADBEC"));
        }
        Hit(x - 3, 386, 50, 67, playlist ? "Playlist" : "Equalizer", playlist ? "list" : "eq");
    }

    private void Skip(bool forward)
    {
        int cx = forward ? 253 : 107;
        Box(cx - 35, 447, 70, 70, 35, Paint("#AB050303"), "#90948363");
        Box(cx - 32, 450, 64, 64, 32, Gradient(false, "#262721", "#1B181A"));
        var path = forward ? "M0,0 L11,7 L0,14 Z M12,0 H15 V14 H12 Z"
                           : "M15,0 L4,7 L15,14 Z M0,0 H3 V14 H0 Z";
        Put(new Path { Fill = Paint("#ECA919"), Data = Geometry.Parse(path) }, cx - 8, 475, 16, 15);
        Hit(forward ? 237 : 72, 449, 51, 65, forward ? "Next" : "Previous", forward ? "next" : "prev");
    }

    internal PowerDeck(Action<string, double> send)
    {
        _send = send;
        Width = 360;
        Height = 640;
        ClipToBounds = true;
        BackgroundLights();

        _rate = Label(37, 31, 142, "", 17, "#F2F6F9", true);
        _bits = Label(34, 59, 143, "", 17, "#F2F6F9", true);
        _repeat = Glyph(221, 32, "\uE8EE", 17, "#82DFEA");
        _shuffle = Glyph(258, 30, "\uE8B1", 17, "#B3B1C2");
        Label(275, 30, 35, "EQ", 15, "#CEBFD0", false, true);
        Glyph(325, 30, "\uE8BB", 14, "#CDC0D3");
        Hit(203, 11, 36, 39, "Repeat", "repeat");
        Hit(239, 11, 36, 39, "Shuffle", "shuffle");
        Hit(275, 11, 34, 39, "Equalizer", "eq");
        Hit(309, 11, 36, 39, "Close", "close");
        Hit(25, 17, 150, 53, "Settings", "settings");

        Box(9, 84, 126, 29, 8, Gradient(false, "#20A0ABCD", "#050D1A34", "#0DB9BDCE"));
        _speaker = Glyph(25, 98, "\uE767", 17, "#FFFFFF");
        Hit(5, 82, 26, 35, "Mute", "mute");
        _volume = Meter(38, 98, 89, true);
        Brush bars = Gradient(false, "#FFD847", "#F9FF34", "#DBFA4A");
        for (int i = 0; i < 16; i++)
            _bars.Add(Box(203 + i * 9, 107, 6.5, 10, 1.3, bars));
        Hit(200, 75, 146, 48, "Equalizer", "eq");
        Label(25, 136, 48, "Track", 16, "#E8E4EF");
        _track = Label(76, 136, 264, "", 17, "#7BD9D9", true);
        Hit(20, 120, 174, 29, "Playlist", "list");

        Box(12, 149, 336, 216, 9, Paint("#45020003"));
        Box(15, 152, 330, 210, 7, Gradient(false, "#281E282B", "#2BAFC497", "#23433A27"), "#2513141D");
        Box(16, 154, 328, 207, 6, Paint("#18C6C8AB"));
        Glow(182, 317, 187, 49, "#5A99C724", 30);
        Cover();
        _title = Label(138, 180, 199, "", 17, "#E6F87C", true);
        Hit(135, 159, 205, 75, "Playlist", "list");
        Ratings();
        _time = Label(27, 286, 116, "0:00", 16, "#E8E4D5");
        _duration = Label(207, 286, 126, "0:00", 16, "#E8E4D5");
        _duration.TextAlignment = TextAlignment.Right;
        _seek = Meter(28, 312, 307, false);
        _next = Label(25, 340, 312, "", 16, "#E6E2D6");
        Hit(19, 329, 320, 28, "Playlist", "list");

        SideKey(19, true);
        SideKey(297, false);
        Put(new Path
        {
            Stroke = Gradient(true, "#8A35323C", "#97716A4C", "#77684A6A"),
            StrokeThickness = 1.2,
            Data = Geometry.Parse("M0,517 H31 C48,517 44,483 75,483 H285 C316,483 312,517 329,517 H360")
        }, 0, 0, 360, 520);
        Skip(false);
        Skip(true);
        Box(122, 424, 116, 116, 58, Paint("#080706"), "#92428B71");
        Box(126, 428, 108, 108, 54, Gradient(false, "#32372A", "#252220", "#222324"), "#38161912");
        _play = Glyph(180, 481, "\uE768", 22, "#F4AA11");
        Hit(124, 426, 112, 112, "Play or pause", Toggle);

        Box(0, 580, 360, 60, 0, Gradient(false, "#19D5D9D2", "#0FFFFFFF", "#16AEC7CF"), "#516D7172");
        foreach (var x in new[] { 119, 239 }) Box(x, 581, 1, 58, 0, Paint("#36585367"));
        Label(0, 610, 120, "Options", 21, "#FFFFFF", false, true);
        _softPlay = Label(120, 610, 120, "Play", 21, "#FFFFFF", false, true);
        Label(240, 610, 120, "Hide", 21, "#FFFFFF", false, true);
        Hit(0, 581, 120, 59, "Options", "options");
        Hit(120, 581, 120, 59, "Play or pause", Toggle);
        Hit(240, 581, 120, 59, "Minimize", "minimize");
    }

    private void Toggle() => _send(_available ? "toggle" : "open", 0);

    internal void Update(DeckState s)
    {
        _art.Source=s.Artwork;
        _available = s.Active || s.Items.Length != 0;
        _playing = s.Playing;
        _rate.Text = string.IsNullOrWhiteSpace(s.Rate) ? "Power MP3" : s.Rate;
        _bits.Text = string.IsNullOrWhiteSpace(s.Bitrate) ? (s.Active ? s.Format : "CC Player") : s.Bitrate;
        _speaker.Text = s.Muted || s.Volume <= 0 ? "\uE74F" : "\uE767";
        _repeat.Text = s.Repeat == 2 ? "\uE8ED" : "\uE8EE";
        _repeat.Foreground = s.Repeat == 0 ? _muted : _cyan;
        _shuffle.Foreground = s.Shuffle ? _cyan : _muted;
        _track.Text = $"{Math.Max(0, s.Index + 1)}/{s.Items.Length}";
        _title.Text = s.Active ? s.Title : "Open a file";
        string key = s.Active ? s.Title : "";
        if (key != _key) { _key = key; ShowRating(); }
        _time.Text = s.Elapsed;
        _duration.Text = s.Duration;
        _volume(s.Muted ? 0 : s.Volume);
        _seek(s.Progress);
        _next.Text = !string.IsNullOrWhiteSpace(s.Next) ? "Next:  " + s.Next
            : !string.IsNullOrWhiteSpace(s.Status) ? s.Status : s.Active ? s.Format : "Tap the cover to open a file";
        _play.Text = _playing ? "\uE769" : "\uE768";
        _softPlay.Text = _playing ? "Pause" : "Play";

        // Decorative spectrum, animated only during playback.
        if (_playing) _phase = (_phase + 1) % 360;
        ReadOnlySpan<int> baseline = [16, 10, 31, 33, 22, 16, 11, 14, 13, 13, 14, 19, 16, 19, 17, 7];
        for (int i = 0; i < _bars.Count; i++)
        {
            var height = _playing
                ? Math.Clamp(baseline[i] + 8 * Math.Sin(_phase * 1.3 + i * .79) + 4 * Math.Sin(i * 2.7 - _phase), 4, 38)
                : baseline[i];
            _bars[i].Height = height;
            SetTop(_bars[i], 117 - height);
        }
    }
}
