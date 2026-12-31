using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using Path = System.IO.Path;

namespace CloudCoreMediaPlayer;

// Native coordinate spaces, scaled by MusicArt. All labels and control positions
// follow the shared player state, including changes from media keys and menus.
internal sealed partial class FreshDeck : Canvas
{
    private readonly Action<string, double> _send;
    private readonly List<Action<DeckState>> _refresh = [];
    private readonly Dictionary<string, SolidColorBrush> _paints = [];
    private readonly string _accent;
    private readonly string _ink;
    private string? _folder;
    private Image _cover = null!;
    private int _first;
    internal string SkinId { get; }

    internal FreshDeck(string id, Action<string, double> send)
    {
        SkinId = id;
        _send = send;
        ClipToBounds = true;
        (Width, Height, _accent, _ink) = id switch
        {
            "jet" => (670, 300, "#66FFFF", "#243746"),
            "aimp" => (610, 340, "#FFAD35", "#F7F4F0"),
            "nokia" => (360, 540, "#AAF5FF", "#FFFFFF"),
            "walkman" => (360, 540, "#FF7626", "#FFF7EE"),
            "sony" => (600, 366, "#FB9B3D", "#E1E5ED"),
            _ => throw new ArgumentException("Unknown music deck", nameof(id))
        };
        switch (id)
        {
            case "jet": Jet(); break;
            case "aimp": Amber(); break;
            case "nokia": Mobile(); break;
            case "walkman": Pocket(); break;
            case "sony": Cassette(); break;
        }
        Update(new DeckState());
    }

    internal void Update(DeckState state)
    {
        _first = Math.Min(Math.Max(0, state.Items.Length - 3), Math.Max(0, state.Index - 1));
        foreach (var refresh in _refresh) refresh(state);
        string? folder = Path.GetDirectoryName(state.FilePath);
        if (folder == _folder) return;
        _folder = folder;
        _cover.Source = folder == null ? null : LocalArt(folder);
    }

    // Load only local album covers. The OnLoad cache releases the source file immediately.
    private static ImageSource? LocalArt(string folder)
    {
        if (!MediaFiles.IsLocalPath(folder)) return null;
        foreach (string name in new[] { "cover.jpg", "folder.jpg", "cover.png", "folder.png" })
        {
            try
            {
                var file = new FileInfo(Path.Combine(folder, name));
                if (!file.Exists || file.Length > 8 * 1024 * 1024 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                using var stream = file.OpenRead();
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var frame = decoder.Frames[0];
                int w = frame.PixelWidth, h = frame.PixelHeight;
                if (w < 1 || h < 1 || (long)w * h > 40000000 || w > 4L * h || h > 4L * w) continue;
                stream.Position = 0;
                var picture = new BitmapImage();
                picture.BeginInit();
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.StreamSource = stream;
                if (w <= h) picture.DecodePixelWidth = Math.Min(360, w);
                else picture.DecodePixelHeight = Math.Min(360, h);
                picture.EndInit();
                picture.Freeze();
                return picture;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or
                ArgumentException or FormatException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        }
        return null;
    }

    private SolidColorBrush Paint(string hex)
    {
        if (_paints.TryGetValue(hex, out var brush)) return brush;
        brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return _paints[hex] = brush;
    }

    private Brush Fade(params string[] colors)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (int i = 0; i < colors.Length; i++) brush.GradientStops.Add(new GradientStop(Paint(colors[i]).Color, (double)i / (colors.Length - 1)));
        brush.Freeze();
        return brush;
    }

    private T Put<T>(T child, double x, double y, double w, double h, bool hit = false) where T : FrameworkElement
    {
        child.Width = w;
        child.Height = h;
        child.IsHitTestVisible = hit;
        SetLeft(child, x);
        SetTop(child, y);
        if (hit) WindowChrome.SetIsHitTestVisibleInChrome(child, true);
        Children.Add(child);
        return child;
    }

    private Border Box(double x, double y, double w, double h, Brush color, double radius = 0, string? stroke = null) =>
        Put(new Border { Background = color, CornerRadius = new CornerRadius(radius),
            BorderThickness = new Thickness(stroke == null ? 0 : 1), BorderBrush = stroke == null ? null : Paint(stroke) }, x, y, w, h);

    private void Ring(double x, double y, double size, Brush color, string? stroke = null) =>
        Put(new Ellipse { Fill = color, Stroke = stroke == null ? null : Paint(stroke), StrokeThickness = 1 }, x - size / 2, y - size / 2, size, size);

    private TextBlock Text(double x, double cy, double w, double size, string label, string? tint = null,
        bool center = false, bool heavy = false, string font = "Segoe UI") =>
        Put(new TextBlock { Text = label, Foreground = Paint(tint ?? _ink), FontSize = size, FontFamily = new FontFamily(font),
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
            FontWeight = heavy ? FontWeights.SemiBold : FontWeights.Normal,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left }, x, cy - size * .69, w, size * 1.52);

    private void Live(double x, double cy, double w, double size, Func<DeckState, string> value,
        string? tint = null, bool center = false, bool heavy = false, string font = "Segoe UI")
    {
        var label = Text(x, cy, w, size, "", tint, center, heavy, font);
        _refresh.Add(state => label.Text = value(state));
    }

    private void Hit(double x, double y, double w, double h, string command, string tip, int row = -1)
    {
        var button = Put(new Button { Style = null, Opacity = 0, Background = Brushes.White, BorderThickness = new Thickness(0),
            Tag = command, ToolTip = tip, Cursor = Cursors.Hand }, x, y, w, h, true);
        AutomationProperties.SetName(button, tip);
        button.MouseEnter += (_, _) => button.Opacity = .18;
        button.MouseLeave += (_, _) => button.Opacity = button.IsKeyboardFocused ? .18 : 0;
        button.GotKeyboardFocus += (_, _) => button.Opacity = .18;
        button.LostKeyboardFocus += (_, _) => button.Opacity = 0;
        button.Click += (_, _) => _send(command, row < 0 ? 0 : _first + row);
        if (row >= 0) _refresh.Add(s => button.IsEnabled = _first + row < s.Items.Length);
    }

    private void Keycap(double x, double y, double w, double h, string command, string label, double size = 13,
        string? tint = null, Brush? face = null, double radius = 4)
    {
        if (face != null) Box(x, y, w, h, face, radius, "#56000000");
        var caption = Text(x, y + h / 2, w, size, label, tint, true, true);
        if (command is "shuffle" or "repeat")
            _refresh.Add(s => caption.Foreground = Paint((command == "shuffle" ? s.Shuffle : s.Repeat != 0)
                ? SkinId == "jet" ? "#0076A9" : _accent : tint ?? _ink));
        Hit(x, y, w, h, command, label);
    }

    private void Icon(double cx, double cy, double w, double h, string command, double size, string? tint = null)
    {
        var (glyph, label) = command switch
        {
            "toggle" => ("\uE768", "Play or pause"), "next" => ("\uE893", "Next"), "prev" => ("\uE892", "Previous"),
            "stop" => ("\uE71A", "Stop"), "mute" => ("\uE995", "Mute"), "open" => ("\uE8DA", "Open files"),
            "options" => ("\uE700", "Options"), "settings" => ("\uE713", "Settings"), "minimize" => ("\uE921", "Minimize"),
            "close" => ("\uE8BB", "Close"), "list" => ("\uE90B", "Playlist"), "eq" => ("\uE9E9", "Equalizer"),
            "shuffle" => ("\uE8B1", "Shuffle"), "repeat" => ("\uE8EE", "Repeat"),
            _ => throw new ArgumentException(nameof(command))
        };
        var icon = Text(cx - w / 2, cy + size * .17, w, size, glyph, tint, true, font: "Segoe MDL2 Assets");
        if (command == "toggle") _refresh.Add(s => icon.Text = s.Playing ? "\uE769" : "\uE768");
        if (command == "mute") _refresh.Add(s => icon.Text = s.Muted || s.Volume == 0 ? "\uE74F" : "\uE995");
        if (command is "repeat" or "shuffle")
            _refresh.Add(s =>
            {
                icon.Foreground = Paint((command == "shuffle" ? s.Shuffle : s.Repeat != 0) ? _accent : tint ?? _ink);
                if (command == "repeat") icon.Text = s.Repeat == 2 ? "\uE8ED" : glyph;
            });
        Hit(cx - w / 2, cy - h / 2, w, h, command, label);
    }

    private void Meter(double x, double y, double width, bool volume = false, string track = "#55000000")
    {
        string command = volume ? "volume" : "seek";
        double height = volume ? 5 : 7;
        Box(x, y - height / 2, width, height, Paint(track), 3);
        var fill = Box(x, y - height / 2, 0, height, Paint(_accent), 3);
        var knob = Box(x - 5, y - 7, 10, 14, Fade("#FFFFFF", "#B8C4D3"), 3, "#80000000");
        var slider = Put(new Slider { Style = null, Opacity = 0, Minimum = 0, Maximum = 1, SmallChange = .02, LargeChange = .1,
            IsMoveToPointEnabled = true, Cursor = Cursors.Hand, Tag = command, ToolTip = volume ? "Volume" : "Seek" },
            x - 6, y - 12, width + 12, 24, true);
        AutomationProperties.SetName(slider, volume ? "Volume" : "Seek");
        bool syncing = false;
        slider.ValueChanged += (_, _) => { if (!syncing) _send(command, slider.Value); };
        _refresh.Add(s =>
        {
            double value = Math.Clamp(volume ? s.Muted ? 0 : s.Volume : s.Progress, 0, 1);
            syncing = true;
            if (!slider.IsMouseCaptureWithin) slider.Value = value;
            syncing = false;
            fill.Width = width * value;
            SetLeft(knob, x - 5 + width * value);
        });
    }

    private void Sleeve(double x, double y, double size, string top, string bottom)
    {
        Box(x - 2, y - 2, size + 4, size + 4, Paint("#14000000"), 3, "#75FFFFFF");
        Box(x, y, size, size, Fade(top, bottom));
        for (int i = 0; i < 14; i++)
        {
            double height = size * (.12 + .35 * Math.Abs(Math.Sin(i * 2.6)));
            Box(x + size * (.04 + .067 * i), y + size - height, size * .04, height, Paint("#3AFFFFFF"));
        }
        double cx = x + size / 2, cy = y + size / 2;
        Ring(cx, cy, size * .76, Fade("#161922", "#4B5162", "#0C0D10"), "#40000000");
        for (int i = 1; i <= 5; i++) Ring(cx, cy, size * (.4 + i * .055), Brushes.Transparent, "#24FFFFFF");
        Ring(cx, cy, size * .32, Paint(_accent));
        Ring(cx, cy, size * .085, Paint("#121925"));
        _cover = Put(new Image { Stretch = Stretch.UniformToFill }, x, y, size, size);
        Hit(x, y, size, size, "open", "Open audio or video");
    }

    private static string Details(DeckState s) => s.Active ? $"{s.Format}   {s.Rate}   {s.Bitrate}" : "Open a song to begin";
    private static string Next(DeckState s) => s.Next.Length > 0 ? "Next    " + s.Next : "End of playlist";
    private static string Position(DeckState s) => $"{Math.Max(0, s.Index + 1):00} / {s.Items.Length:00}";

    // Brushed alloy console, inset cyan display, transport bank and rotary volume.
    private void Jet()
    {
        Background = Fade("#A9B7C5", "#FBFDFD", "#AEBECF", "#D1D6DD", "#8190A0");
        var metal = Fade("#FAFEFF", "#D3DBE5", "#A1B5C9");
        Box(0, 0, Width, 34, Fade("#EDF6FF", "#AFC0CE"), 0, "#95AABA");
        Text(21, 16, 154, 16, "CC   /   JET AUDIO", heavy: true);
        Keycap(176, 1, 72, 31, "options", "Options");
        Keycap(250, 1, 60, 31, "files", "Files");
        Keycap(311, 1, 76, 31, "settings", "Settings");
        Icon(610, 16, 36, 30, "minimize", 13);
        Icon(648, 16, 36, 30, "close", 13);
        Box(13, 43, 645, 142, Fade("#334453", "#E6EEF3"), 14);
        Box(16, 46, 639, 136, Fade("#071525", "#13394A", "#051526"), 12, "#4D697A");
        Sleeve(31, 61, 104, "#416983", "#072C42");
        Live(153, 72, 343, 21, s => s.Title, _accent, heavy: true);
        Live(153, 102, 342, 14, s => s.Status.Length > 0 ? s.Status : Details(s), "#A7C5D7");
        Live(153, 126, 342, 13, s => s.Index < 0 ? $"{s.Items.Length} songs queued" : Next(s), "#BEDDEA");
        Live(494, 80, 146, 33, s => s.Elapsed, _accent, true, font: "Consolas");
        Live(492, 115, 149, 16, s => Position(s) + "   " + s.Duration, "#98CADA", true, font: "Consolas");
        Meter(156, 155, 474, track: "#305266");

        string[] keys = ["prev", "toggle", "stop", "next", "open"];
        for (int i = 0; i < keys.Length; i++)
        {
            int cx = 49 + 64 * i;
            bool play = keys[i] == "toggle";
            Ring(cx, 226, play ? 62 : 52, Fade("#394A5A", "#EFFBFF"));
            Ring(cx, 226, play ? 56 : 46, play ? Fade("#4EC7FA", "#046496") : metal, "#9AABB6");
            Icon(cx, 226, 54, 52, keys[i], play ? 25 : 18, play ? "#FFFFFF" : _ink);
        }
        Keycap(20, 264, 76, 25, "shuffle", "Shuffle", face: metal);
        Keycap(99, 264, 76, 25, "repeat", "Repeat", face: metal);
        Keycap(178, 264, 76, 25, "list", "Playlist", face: metal);
        Keycap(257, 264, 76, 25, "eq", "EQ", face: metal);
        Box(351, 200, 2, 86, Paint("#990D2636"));
        Box(353, 200, 1, 86, Brushes.White);
        Text(376, 211, 175, 12, "OUTPUT   /   VOLUME", heavy: true);
        Icon(390, 244, 36, 34, "mute", 17);
        Meter(420, 244, 115, true);
        Keycap(373, 264, 82, 25, "audio", "Music", face: metal);
        Keycap(458, 264, 87, 25, "about", "About", face: metal);
        Ring(605, 241, 91, Fade("#203342", "#F7FBFF"));
        Ring(605, 241, 81, Fade("#F4FAFD", "#B5C6D1", "#E9F4FD"), "#35485A");
        Ring(605, 241, 62, Fade("#B1BDC9", "#E9EDF1"));
        var pointer = Box(602, 203, 6, 15, Paint("#087BAA"), 2);
        var spin = new RotateTransform(0, 3, 38);
        pointer.RenderTransform = spin;
        _refresh.Add(s => spin.Angle = -140 + (s.Muted ? 0 : s.Volume) * 280);
        Icon(605, 241, 76, 76, "mute", 20);
    }

    // Graphite and amber desktop deck with a live three-row playlist.
    private void Amber()
    {
        Background = Fade("#47474D", "#111217");
        Box(0, 0, Width, 3, Paint(_accent));
        Icon(24, 23, 38, 34, "options", 16, _accent);
        Text(53, 22, 207, 15, "CC  /  AMBER", _accent, heavy: true);
        Keycap(320, 5, 76, 35, "settings", "Settings");
        Keycap(398, 5, 49, 35, "eq", "EQ");
        Keycap(450, 5, 68, 35, "list", "Playlist");
        Icon(548, 22, 34, 32, "minimize", 13);
        Icon(586, 22, 34, 32, "close", 13);
        Box(12, 43, 586, 121, Paint("#111318"), 6, "#575B62");
        Sleeve(24, 55, 96, "#F77615", "#44172D");
        Live(136, 68, 441, 20, s => s.Title, _accent, heavy: true);
        Live(136, 102, 250, 13, s => s.Status.Length > 0 ? s.Status : Details(s), "#BEC0CE");
        Live(396, 102, 184, 17, s => s.Elapsed + " / " + s.Duration, _accent, true, font: "Consolas");
        Meter(139, 135, 438, track: "#585E64");

        string[] keys = ["prev", "toggle", "stop", "next", "open"];
        for (int i = 0; i < keys.Length; i++)
        {
            int cx = 35 + i * 47;
            bool play = keys[i] == "toggle";
            if (play) Ring(cx, 193, 44, Fade("#FFC468", "#FE8608"), "#A45E00");
            Icon(cx, 193, 44, 42, keys[i], play ? 22 : 16, play ? "#1E2025" : _ink);
        }
        Icon(291, 193, 42, 36, "shuffle", 17);
        Icon(334, 193, 42, 36, "repeat", 17);
        Icon(411, 193, 40, 36, "mute", 18);
        Meter(440, 193, 140, true, "#A09B94");
        Box(12, 221, 586, 108, Paint("#16171B"), 5, "#55565C");
        for (int i = 0; i < 3; i++)
        {
            int row = i, y = 225 + i * 34;
            var bg = Box(16, y, 578, 32, Paint("#1D1F23"), 2);
            var track = Text(33, y + 16, 514, 14, "");
            var stamp = Text(549, y + 16, 32, 12, "", _accent, true);
            _refresh.Add(s =>
            {
                int index = _first + row;
                bool selected = index == s.Index;
                bg.Background = Paint(selected ? "#47351E" : "#1D1F23");
                track.Foreground = Paint(selected ? _accent : _ink);
                track.Text = index < s.Items.Length ? $"{index + 1:00}       {s.Items[index]}" :
                    index == 0 ? "Your playlist is empty" : "";
                stamp.Text = selected ? "●" : "";
            });
            Hit(16, y, 578, 32, "select", "Play playlist track", row);
        }
    }

    // Blue S60-style soft keys with a silver transport pad.
    private void Mobile()
    {
        Background = Fade("#0046A1", "#2B83DB", "#0950A7", "#002E83");
        Box(0, 0, 360, 42, Fade("#98DEFF", "#3B8ACC", "#1B5AAB"));
        Icon(21, 21, 36, 34, "options", 17);
        Text(44, 20, 189, 18, "Music player", heavy: true);
        Icon(261, 21, 35, 34, "list", 17);
        Icon(299, 21, 35, 34, "minimize", 14);
        Icon(337, 21, 35, 34, "close", 14);
        Box(0, 42, 360, 32, Paint("#550F345B"));
        Live(16, 57, 185, 15, s => s.Playing ? "Now playing" : s.Active ? "Paused" : "My music", heavy: true);
        Live(239, 57, 104, 15, Position, "#E5F7FF", true);
        Sleeve(99, 91, 162, "#7CDBE8", "#1A4397");
        Icon(50, 134, 48, 45, "shuffle", 21);
        Icon(50, 201, 48, 45, "repeat", 21);
        Icon(310, 134, 48, 45, "eq", 21);
        Icon(310, 201, 48, 45, "open", 21);
        Live(12, 278, 336, 20, s => s.Title, center: true, heavy: true);
        Live(12, 306, 336, 14, s => s.Status.Length == 0 ? Details(s) : s.Status, "#DBECFD", true);
        Live(10, 340, 61, 14, s => s.Elapsed, center: true);
        Meter(80, 340, 200);
        Live(289, 340, 61, 14, s => s.Duration, center: true);
        Icon(71, 375, 40, 32, "mute", 18);
        Meter(102, 375, 181, true);
        Box(63, 406, 234, 74, Fade("#ECF8FF", "#8194AE", "#CEE0F9"), 36, "#23496B");
        Box(70, 413, 220, 60, Fade("#DFEFEF", "#A6BEDB"), 30, "#BBFFFFFF");
        Ring(180, 443, 98, Fade("#F4FCFF", "#6D87A4"), "#152E51");
        Ring(180, 443, 82, Fade("#B9CFEB", "#FFFFFF"), "#4E6D8E");
        Ring(180, 443, 64, Fade("#238FE7", "#073B8C"), "#5A7391");
        Icon(101, 443, 58, 54, "prev", 23, "#183B66");
        Icon(180, 443, 68, 68, "toggle", 29);
        Icon(259, 443, 58, 54, "next", 23, "#183B66");
        Box(0, 500, 360, 40, Fade("#73ABDF", "#1555A2", "#174393"), 0, "#6598CF");
        Keycap(0, 500, 119, 40, "options", "Options", 16);
        Keycap(120, 500, 119, 40, "stop", "Stop", 16);
        Keycap(240, 500, 119, 40, "minimize", "Hide", 16);
    }

    // Orange-on-black pocket player with layered waveform ribbons.
    private void Pocket()
    {
        Background = Fade("#171415", "#402617", "#1F1714", "#070606");
        for (int i = 0; i < 14; i++)
        {
            var wave = new Polyline { Stroke = Paint(i % 3 == 0 ? "#A4FF8B24" : "#56FF5017"), StrokeThickness = 2 };
            for (int x = 0; x <= 360; x += 3) wave.Points.Add(new Point(x, 50 + 37 * Math.Sin(.016 * x + .13 * i) + 3.8 * i));
            Put(wave, 0, 88, 360, 150);
        }
        Box(0, 0, 360, 43, Paint("#C00A0A0A"));
        Text(19, 21, 192, 16, "CC  /  POCKET", _accent, heavy: true);
        Icon(259, 21, 36, 34, "settings", 17);
        Icon(299, 21, 36, 34, "minimize", 14);
        Icon(338, 21, 36, 34, "close", 14);
        Live(24, 62, 194, 14, s => s.Playing ? "Now playing" : s.Active ? "Paused" : "Music", heavy: true);
        Live(238, 62, 104, 14, Position, "#EBCDB4", true);
        Box(95, 86, 180, 180, Paint("#64000000"), 4);
        Sleeve(90, 80, 180, "#FFC95C", "#DA3608");
        Live(16, 286, 328, 20, s => s.Title, _accent, true, true);
        Live(16, 314, 328, 14, s => s.Status.Length > 0 ? s.Status :
            s.Index < 0 ? "Select the record to open a song" : Next(s), "#EFDDCF", true);
        Meter(25, 342, 310, track: "#604439");
        Live(20, 365, 82, 14, s => s.Elapsed);
        Live(255, 365, 83, 14, s => s.Duration, center: true);
        Icon(131, 366, 42, 33, "shuffle", 16);
        Icon(180, 366, 42, 33, "repeat", 16);
        Icon(229, 366, 42, 33, "eq", 17);
        Ring(180, 423, 75, Fade("#FFB871", "#FF5D00", "#DA4613"));
        Ring(180, 423, 65, Fade("#392A24", "#180C07"), "#4B2710");
        Icon(180, 423, 68, 68, "toggle", 29, _accent);
        Icon(89, 423, 58, 54, "prev", 22);
        Icon(271, 423, 58, 54, "next", 22);
        Icon(61, 479, 42, 31, "mute", 17);
        Meter(91, 479, 217, true, "#66493A");
        Box(0, 500, 360, 40, Fade("#43342B", "#17100F"), 0, "#70452E");
        Keycap(0, 500, 118, 40, "options", "Options", 16);
        Keycap(121, 500, 118, 40, "list", "Playlist", 16);
        Keycap(242, 500, 118, 40, "stop", "Stop", 16);
    }
}
