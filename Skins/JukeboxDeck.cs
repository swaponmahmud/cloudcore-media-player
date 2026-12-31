using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using ShapePath = System.Windows.Shapes.Path;

namespace CloudCoreMediaPlayer;

// Coordinates follow the original 240 by 320 handset display. The host scales
// the whole deck, including its hit regions, rather than scaling the text alone.
internal sealed class JukeboxDeck : Canvas
{
    private readonly Action<string, double> _send;
    private readonly TextBlock _artist, _title, _elapsed, _duration, _track, _next, _details, _message;
    private readonly Rectangle _position;
    private readonly ShapePath _toggle, _speaker;
    private readonly Button _play;
    private readonly List<ShapePath> _volume = [];
    private readonly Image _art;
    private readonly Brush _on = Fill("#23E139"), _off = Fill("#617271");
    private static readonly Geometry StartMark = Shape("M117,269 L126,274.5 117,280 Z");
    private static readonly Geometry PauseMark = Shape("M116,269 H119 V280 H116 Z M121,269 H124 V280 H121 Z");
    private const string Ink = "#16162A", Panel = "#C5C1F8";

    internal JukeboxDeck(Action<string, double> send)
    {
        _send = send;
        Width = 240;
        Height = 320;
        ClipToBounds = true;
        UseLayoutRounding = false;
        Background = Fill("#C7FFC9");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        // System strip and pin-striped title bar.
        Box(0, 0, 240, 19, Fill("#FEFEFF"));
        Glyph("M1,2 H20 L10.5,12 Z M1,6 L10.5,14 20,6 20,9 10.5,17 1,9 Z", "#273B42");
        Glyph("M4,3 H17 L10.5,10 Z", "#9FB7BF");
        for (int i = 0; i < 5; i++) Box(22 + i * 4, 12 - i * 2.5, 3, i * 2.5 + 3, Fill("#2EA5E5"));
        Box(194.5, 3.5, 20, 11, Fill("#F5F8FB"), "#273539", 1);
        Box(215, 6, 2, 6, Fill("#25322D"));
        Box(196, 5, 15, 8, Fade("#EFFFC6", "#6BAD02"));
        Glyph("M221,4 H231 V1 L238,5 231,9 V6 H221 Z M237,10 H226 V8 L219,12 226,16 V13 H237 Z", "#141310");
        Key(0, 0, 21, 18, "minimize", "Minimize");
        Key(21, 0, 23, 18, "eq", "Equalizer");
        Key(192, 0, 48, 18, "shuffle", "Shuffle");
        Box(.5, 18.5, 239, 20, Fade("#E1E1FF", "#B4AFFF"), Ink, 6);
        for (int i = 0; i < 9; i++) Box(2, 20 + 2 * i, 236, .5, Fill("#41FFFFFF"));
        Label("LCG Jukebox", 30, 18, 180, 17, 13, Ink, true, TextAlignment.Center);
        Box(33, 35, 174, .7, Fade("#BBB6FD", "#716EAC"));
        Box(219.5, 23.5, 11, 11, Fill("#C7C5FF"), Ink, 1);
        Glyph("M221,26 H229 L225,32 Z", Ink);
        Key(211, 18, 28, 21, "settings", "Settings");

        // The two upper readouts are the seek control and the playback clock.
        Box(5.5, 59.5, 228, 133, Fill(Panel), Ink, 4);
        Box(12.5, 66.5, 53, 16, Fill("#9192BF"), Ink, 2);
        _position = Put(new Rectangle { Height = 13, Fill = Fade("#A6EEFF", "#628DC5") }, 14, 68);
        Track(10, 64, 58, 22, "seek", "Seek", false);
        Box(76.5, 61.5, 53, 50, Fill("#CAC7FF"), "#CCCDFF", 1);
        Glyph("M88,86 L91,80 95,88 101,77 107,87 111,82 119,94 H88 Z", "#D2D2FF");
        _art=Put(new Image { Width=51,Height=47,Stretch=Stretch.UniformToFill },77.5,62.5);
        Box(133.5, 61.5, 97, 34, Fill("#484961"), "#696880", 1);
        _elapsed = Label("", 135, 61, 94, 19, 15, "#E6EBFF", true, TextAlignment.Center);
        _duration = Label("", 135, 79, 94, 16, 11, "#C3C7E6", false, TextAlignment.Center);
        Label("Artist", 13, 101, 60, 14, 10, "#696691").FontStyle = FontStyles.Italic;
        _artist = Label("", 13, 112, 159, 17, 12, Ink);
        Rule(129);
        Label("Title", 13, 136, 60, 14, 10, "#696691").FontStyle = FontStyles.Italic;
        _title = Label("", 13, 147, 159, 16, 12, Ink);
        Rule(163);
        _details = Label("", 12, 168, 215, 17, 11, "#383661", false, TextAlignment.Center);
        Key(7, 96, 173, 69, "open", "Open audio or video");
        Key(75, 60, 56, 41, "open", "Open files");
        Key(8, 165, 222, 25, "eq", "Equalizer");

        // A segmented volume wedge with a separate speaker/mute key.
        Box(185.5, 100.5, 44, 62, Fill("#9293BF"), Ink, 2);
        for (int i = 0; i < 18; i++)
        {
            int y = 158 - i * 3;
            int left = 222 - i;
            var segment = Glyph($"M{left},{y} H228 V{y + 2} H{left + 1} Z", "#20DA3C");
            segment.Stroke = Fill("#18352E");
            segment.StrokeThickness = .7;
            _volume.Add(segment);
        }
        Put(new Ellipse { Width = 19, Height = 23, Fill = Fade("#32343B", "#DDDDDD"), Stroke = Fill("#2B2E35") }, 188, 136);
        Put(new Ellipse { Width = 15, Height = 19, Fill = Fade("#E2DFDF", "#454754"), Stroke = Fill("#454651") }, 190, 138);
        _speaker = Glyph("M192,145 H195 L200,141 V154 L195,150 H192 Z", "#373740");
        Track(206, 102, 24, 60, "volume", "Volume", true);
        Key(185, 132, 21, 30, "mute", "Mute or unmute");

        _message = Label("", 6, 193, 228, 17, 10, "#324E46", false, TextAlignment.Center);
        Box(5.5, 211.5, 228, 35, Fill(Panel), Ink, 4);
        Label("Next", 11, 212, 45, 14, 10, "#6B6990").FontStyle = FontStyles.Italic;
        _track = Label("Track: 0/0", 47, 211, 144, 16, 12, Ink, false, TextAlignment.Center);
        _next = Label("Open files", 11, 226, 218, 18, 12, "#56537E");
        Key(6, 211, 228, 36, "list", "Playlist");
        Transport(60);
        Transport(120);
        Transport(180);
        Glyph("M59,269 L54,274 59,279 H61 L56,274 61,269 Z M64,269 L59,274 64,279 H66 L61,274 66,269 Z", Ink);
        Glyph("M176,269 L181,274 176,279 H174 L179,274 174,269 Z M181,269 L186,274 181,279 H179 L184,274 179,269 Z", Ink);
        _toggle = Put(new ShapePath { Data = StartMark, Fill = Fill("#D5D7FF"), Stroke = Fill(Ink), StrokeThickness = 1.5 }, 0, 0);
        Key(41, 256, 38, 37, "prev", "Previous track");
        _play = Key(101, 256, 38, 37, "toggle", "Play");
        Key(161, 256, 38, 37, "next", "Next track");
        Box(.5, 301.5, 239, 22, Fade("#DFE0FF", "#ABA8ED"), Ink, 5);
        for (int i = 0; i < 8; i++) Box(1, 304 + 2 * i, 238, .6, Fill("#4AFFFFFF"));
        Label("Menu", 13, 302, 72, 18, 12, Ink, true);
        Label("Exit", 158, 302, 66, 18, 12, Ink, true, TextAlignment.Right);
        Glyph("M233,312 L226,319 H229 L233,315 Z M236,314 L231,319 H234 L236,317 Z", "#5A5884");
        Key(0, 300, 92, 20, "options", "Menu");
        Key(149, 300, 84, 20, "close", "Exit");
    }

    internal void Update(DeckState s)
    {
        _art.Source=s.Artwork;
        string name = s.Title ?? "";
        int split = name.IndexOf(" - ", StringComparison.Ordinal);
        _artist.Text = !s.Active ? "" : split > 0 ? name[..split] : s.Format;
        _title.Text = !s.Active ? "" : split > 0 ? name[(split + 3)..] : name;
        _elapsed.Text = s.Active ? s.Elapsed : "";
        _duration.Text = s.Active ? s.Duration : "";
        _track.Text = $"Track: {Math.Max(0, s.Index + 1)}/{s.Items.Length}";
        _next.Text = s.Items.Length == 0 ? "Open playlist" : s.Next;
        _details.Text = s.Active ? string.Join("   ", new[] { s.Rate, s.Bitrate }.Where(t => !string.IsNullOrWhiteSpace(t))) : "";
        _message.Text = s.Status;
        _toggle.Data = s.Playing ? PauseMark : StartMark;
        _toggle.Fill = s.Playing ? Brushes.Black : Brushes.Transparent;
        string state = s.Playing ? "Pause" : "Play";
        _play.ToolTip = state;
        AutomationProperties.SetName(_play, state);
        _position.Width = 50 * Math.Clamp(s.Progress, 0, 1);
        _speaker.Fill = s.Muted ? Brushes.DarkRed : Brushes.Black;
        int bars = s.Muted ? 0 : (int)Math.Round(s.Volume * _volume.Count);
        for (int i = 0; i < _volume.Count; i++) _volume[i].Fill = i < bars ? _on : _off;
    }

    private void Rule(int y)
    {
        Box(13, y, 159, .8, Fill("#8582AD"));
        Box(13, y + 1, 159, .8, Fill("#E0E2FF"));
    }

    private void Transport(int x)
    {
        Put(new Ellipse { Width = 31, Height = 31, Fill = Fill("#8886B1") }, x - 15.5, 259);
        Put(new Ellipse { Width = 28, Height = 28, Fill = Fade("#C9CCFF", "#AEABEF"), Stroke = Fill("#2D2D45"), StrokeThickness = 1.2 }, x - 14, 260.5);
    }

    private void Track(double x, double y, double width, double height, string command, string tip, bool vertical)
    {
        var field = Put(new Border { Width = width, Height = height, Background = Brushes.Transparent,
            ToolTip = tip, Cursor = Cursors.Hand }, x, y);
        AutomationProperties.SetName(field, tip);
        void Adjust(MouseEventArgs e)
        {
            var p = e.GetPosition(field);
            _send(command, Math.Clamp(vertical ? 1 - p.Y / height : p.X / width, 0, 1));
        }
        field.MouseLeftButtonDown += (_, e) => { field.CaptureMouse(); Adjust(e); e.Handled = true; };
        field.MouseMove += (_, e) =>
        {
            if (!field.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            Adjust(e);
            e.Handled = true;
        };
        field.MouseLeftButtonUp += (_, e) => { field.ReleaseMouseCapture(); e.Handled = true; };
    }

    private Button Key(double x, double y, double width, double height, string command, string tip)
    {
        var key = Put(new DeckKey { Width = width, Height = height, Tag = command, ToolTip = tip,
            Style = null, Template = null, OverridesDefaultStyle = true, Cursor = Cursors.Hand }, x, y);
        AutomationProperties.SetName(key, tip);
        WindowChrome.SetIsHitTestVisibleInChrome(key, true);
        key.Click += (_, _) => _send(command, 0);
        return key;
    }

    private sealed class DeckKey : Button
    {
        private static readonly Brush Hover = Fill("#1BFFFFFF"), Pressed = Fill("#330C095D");
        internal DeckKey()
        {
            IsMouseDirectlyOverChanged += (_, _) => InvalidateVisual();
            IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
        }
        protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnIsPressedChanged(e);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) =>
            dc.DrawRoundedRectangle(IsPressed ? Pressed : IsMouseOver || IsKeyboardFocused ? Hover : Brushes.Transparent,
                null, new Rect(RenderSize), 5, 5);
    }

    private T Put<T>(T element, double x, double y) where T : UIElement
    {
        SetLeft(element, x);
        SetTop(element, y);
        Children.Add(element);
        return element;
    }

    private TextBlock Label(string value, double x, double y, double w, double h, double size, string color,
        bool bold = false, TextAlignment alignment = TextAlignment.Left) =>
        Put(new TextBlock { Width = w, Height = h, Text = value, TextAlignment = alignment, Foreground = Fill(color),
            IsHitTestVisible = false, FontSize = size, FontFamily = new FontFamily("Tahoma"),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis }, x, y);

    private void Box(double x, double y, double width, double height, Brush fill, string? edge = null, double radius = 0) =>
        Put(new Rectangle { Width = width, Height = height, Fill = fill, Stroke = edge == null ? null : Fill(edge),
            RadiusX = radius, RadiusY = radius, IsHitTestVisible = false }, x, y);

    private ShapePath Glyph(string shape, string color) =>
        Put(new ShapePath { Data = Shape(shape), IsHitTestVisible = false, Fill = Fill(color) }, 0, 0);

    private static Geometry Shape(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    private static SolidColorBrush Fill(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return b;
    }

    private static LinearGradientBrush Fade(string first, string last) =>
        new((Color)ColorConverter.ConvertFromString(first), (Color)ColorConverter.ConvertFromString(last), 90);
}
