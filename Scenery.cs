using System.Windows;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

public sealed class Scenery : FrameworkElement
{
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString("#" + hex);
    private static SolidColorBrush Ink(string hex) => new(C(hex));
    private static LinearGradientBrush Fade(string top, string bottom, double angle = 90) =>
        new(C(top), C(bottom), angle);

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualHeight < 1 || ActualWidth < 1) return;
        // Scale both axes with the height so the moon stays round in cinema mode.
        double scale = ActualHeight / 600, width = ActualWidth / scale, moon = width * .74;
        const double shore = 399;
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, 600)));
        var random = new Random(1293);
        double Noise() => random.NextDouble();

        var sky = Fade("071426", "65CED1");
        sky.GradientStops.Add(new GradientStop(C("123753"), .46));
        sky.GradientStops.Add(new GradientStop(C("29748B"), .78));
        dc.DrawRectangle(sky, null, new Rect(0, 0, width, shore));
        void Glow(double x, double y, double rx, double ry, string tint) =>
            dc.DrawEllipse(new RadialGradientBrush(C(tint), C("005FFDE9")), null, new Point(x, y), rx, ry);
        Glow(moon, 345, width * .46, 300, "A579F3D9");
        Glow(moon, 204, 245, 245, "5FA1FFF1");
        Glow(moon, 204, 92, 92, "6DC1FFF3");
        var stars = new[] { Ink("54BAE8EC"), Ink("8BC4F6FD"), Ink("FFE2FFFF") };
        for (int i = 0; i < 340; i++)
        {
            double x = Noise() * width, y = Noise() * 267, size = Math.Pow(Noise(), 4);
            dc.DrawEllipse(stars[(int)(size * 2.1)], null, new Point(x, y), .48 + size, .48 + size);
        }
        dc.DrawEllipse(Fade("F2FFF8", "A9F9DE"), null, new Point(moon, 204), 42, 42);

        dc.DrawRectangle(Fade("327E91", "071627"), null, new Rect(0, shore, width, 600 - shore));
        Glow(moon, 433, 148, 160, "696CF3D9");

        // Each profile is a strip of peaks. The lake mirrors the same broken skyline.
        void Ridge(string peak, string baseColor, double roughness, double trees, params double[] heights)
        {
            var ridge = new StreamGeometry();
            var forest = new StreamGeometry { FillRule = FillRule.Nonzero };
            double floor = trees >= 40 ? 603 : shore + 1;
            using (var edge = ridge.Open())
            using (var pine = forest.Open())
            {
                edge.BeginFigure(new Point(-1, floor), true, true);
                // Fixed sample indices keep the peaks and trees stationary while resizing.
                double offset = 0;
                int nextTree = 0;
                for (int sample = 0; sample <= 601; sample++)
                {
                    double x = width * sample / 600;
                    double p = Math.Min(heights.Length - 1.001, sample / 600d * (heights.Length - 1));
                    int n = (int)p;
                    offset = offset * .8 + (Noise() - .5) * roughness;
                    double y = heights[n] + (heights[n + 1] - heights[n]) * (p - n) + offset;
                    edge.LineTo(new Point(x, y), true, false);
                    if (trees == 0 || sample < nextTree || y >= floor) continue;
                    double h = trees * (.19 + Noise() * .81) * Math.Min(1, (floor - y) / 80);
                    nextTree = sample + (int)Math.Ceiling(h * .0425);
                    pine.BeginFigure(new Point(x, y - h), true, true);
                    for (int side = -1; side <= 1; side += 2)
                        for (int b = 0; b < 16; b++)
                        {
                            double t = (side < 0 ? b : 15 - b) / 15d;
                            double r = (b % 2 == 0 ? .10 : .19) * (.75 + Noise() * .5) * t;
                            pine.LineTo(new Point(x + side * r * h, y - h * (1 - t) + t * 3), true, false);
                        }
                }
                edge.LineTo(new Point(width + 2, floor), true, false);
            }
            ridge.Freeze();
            forest.Freeze();
            dc.DrawGeometry(Fade(peak, baseColor), null, ridge);
            dc.DrawGeometry(Ink(peak), null, forest);
            if (trees >= 40) return;
            dc.PushTransform(new ScaleTransform(1, -.72, 0, shore));
            dc.PushOpacity(.68);
            dc.DrawGeometry(Fade(peak, baseColor), null, ridge);
            dc.Pop();
            dc.Pop();
        }

        Ridge("448D9D", "61B9BC", 6, 0, 250, 257, 302, 267, 310, 211, 266, 201, 243, 270, 324, 303, 333, 277, 234, 273, 223);
        Ridge("215470", "36788A", 6, 0, 233, 302, 276, 330, 243, 265, 176, 242, 284, 269, 330, 346, 331, 297, 314, 239, 176);
        Ridge("123750", "25556C", 4, 6, 271, 217, 251, 193, 223, 292, 273, 313, 341, 328, 364, 382, 354, 351, 314, 279, 273);
        Ridge("0A233B", "14374A", 3, 15, 202, 257, 243, 277, 314, 319, 362, 350, 367, 378, 394, 401, 392, 382, 362, 320, 287);

        var water = new[] { Ink("4706192D"), Ink("4C59ABBE"), Ink("6897EDE5"), Ink("80CCFFF0") };
        for (int i = 0; i < 680; i++)
        {
            double depth = Noise(), y = shore + depth * depth * 200;
            bool light = i < 180;
            double x = light ? moon + (Noise() - Noise()) * (55 + depth * 90) : Noise() * width;
            var ink = water[(light ? 2 : 0) + random.Next(2)];
            dc.DrawRoundedRectangle(ink, null, new Rect(x, y, 2 + Noise() * (6 + depth * 22), .55 + depth * 1.1), 1, 1);
        }

        // Foreground headlands frame the open water.
        Ridge("081A2B", "071322", 3, 54, 243, 283, 312, 356, 386, 413, 438, 475, 565, 625, 547, 435, 377);
        Ridge("050F1B", "050F1B", 5, 92, 325, 362, 417, 455, 479, 501, 557, 595, 630, 649, 642, 565, 488);
        dc.DrawRectangle(Fade("00080F1C", "D3080F1C"), null, new Rect(0, shore, width, 201));
        var shade = Fade("EF080F1C", "00080F1C", 0);
        shade.GradientStops.Add(new GradientStop(C("D0080F1C"), .25));
        shade.GradientStops.Add(new GradientStop(C("00080F1C"), .72));
        dc.DrawRectangle(shade, null, new Rect(0, 0, width, 600));
        dc.Pop();
        dc.Pop();
    }
}
