using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

internal sealed record CustomTheme(string Accent, string Chrome, string Backdrop, string Glow)
{
    public string Layout { get; init; } = "Bottom";
    public string Alignment { get; init; } = "Left";
    public int TitleSize { get; init; } = 40;
    public int PhotoStrength { get; init; } = 85;
    public bool FitPhoto { get; init; }
    public string? PhotoKey { get; init; }
    internal static readonly CustomTheme Default = new("#77F1D1","#112337","#081428","#167A96");
    internal static readonly CustomTheme Dusk = new("#FFB869","#271D36","#21162D","#894D91");
    internal static readonly CustomTheme Day = new("#1364C3","#DFEBF6","#F6FAFF","#8CCBEA");
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, MaxDepth = 2, AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static bool IsColor(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit);

    private CustomTheme Validate()
    {
        if (!IsColor(Accent) || !IsColor(Chrome) || !IsColor(Backdrop) || !IsColor(Glow))
            throw new InvalidDataException("Use #RRGGBB for all four colors.");
        if (Layout is not ("Bottom" or "Top" or "Compact") ||
            Alignment is not ("Left" or "Center" or "Right") ||
            TitleSize is < 24 or > 48 || PhotoStrength is < 10 or > 100 ||
            PhotoKey!=null && !Guid.TryParseExact(PhotoKey,"N",out _))
            throw new InvalidDataException("Unknown skin layout or background.");
        return this;
    }

    internal static CustomTheme Load(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length is < 1 or > 4096) throw new InvalidDataException("Choose a theme file up to 4 KB.");
        return JsonSerializer.Deserialize<CustomTheme>(input,Json)?.Validate()
            ?? throw new InvalidDataException("The theme is empty.");
    }

    internal void Save(string path)
    {
        Validate();
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(this,Json));
            File.Move(temp,path,true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    // Pick the more legible foreground for each surface using relative luminance.
    internal static Brush TextOn(string background)
    {
        var color = (Color)ColorConverter.ConvertFromString(background);
        static double Channel(byte b)
        {
            var n = b/255d;
            return n <= .04045 ? n/12.92 : Math.Pow((n+.055)/1.055,2.4);
        }
        return .2126*Channel(color.R) + .7152*Channel(color.G) + .0722*Channel(color.B) > .179
            ? Brushes.Black : Brushes.White;
    }
    internal Brush CanvasBrush()
    {
        Color start = (Color)ColorConverter.ConvertFromString(Backdrop);
        Color end = (Color)ColorConverter.ConvertFromString(Glow);
        var result = new RadialGradientBrush(end,start)
        {
            Center = new(.97,.84), GradientOrigin = new(.97,.84), RadiusX = .68, RadiusY = 1.12
        };
        result.Freeze();
        return result;
    }
}
