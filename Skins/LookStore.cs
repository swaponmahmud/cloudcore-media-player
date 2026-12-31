using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal sealed record LookSettings(bool Light=false,bool Transparent=false,bool Wallpaper=false,bool Visualizer=true)
{
    internal static string FilePath => Path.Combine(PlayerData.Root,"appearance.json");
    internal static string BackgroundPath => Path.Combine(PlayerData.Root,"background.png");
    internal static LookSettings Read()
    {
        try
        {
            using var file = File.OpenRead(FilePath);
            if (file.Length <= 1024) return JsonSerializer.Deserialize<LookSettings>(file)??new();
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }
    internal static void Store(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllBytes(tmp,bytes); File.Move(tmp,path,true); }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    internal static BitmapSource ReadImage(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>40*1024*1024) throw new InvalidDataException("Maximum wallpaper size is 40 MB.");
        var info=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
        if((long)info.PixelWidth*info.PixelHeight>48_000_000 || info.PixelWidth<1 || info.PixelHeight<1)
            throw new InvalidDataException("Maximum wallpaper resolution is 48 megapixels.");
        stream.Position=0;
        var image=new BitmapImage();
        image.BeginInit();
        image.CacheOption=BitmapCacheOption.OnLoad;
        image.StreamSource=stream;
        if(info.PixelWidth>2560 && info.PixelWidth>=info.PixelHeight) image.DecodePixelWidth=2560;
        else if(info.PixelHeight>2560) image.DecodePixelHeight=2560;
        image.EndInit();
        image.Freeze();
        return image;
    }
    internal static void SaveImage(BitmapSource source,string path)
    {
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream=new MemoryStream();
        encoder.Save(stream);
        Store(path,stream.ToArray());
    }
}

internal sealed record LookPalette(string Name,string Accent,string Chrome,string Backdrop,string Glow)
{
    internal CustomTheme Colors => new(Accent,Chrome,Backdrop,Glow);
    internal static readonly LookPalette[] Included = [
        new("Ocean","#77F1D1","#112337","#081428","#167A96"),
        new("Sunset","#FFB869","#271D36","#21162D","#894D91"),
        new("Daylight","#1364C3","#DFEBF6","#F6FAFF","#8CCBEA"),
        new("Orchid","#E4ADFA","#271733","#240E32","#743C86"),
        new("Arctic","#65CDFF","#132739","#071529","#2C56BC"),
        new("Matcha","#ADDE86","#212C26","#14251E","#476E57")
    ];
    private const string Endpoint="https://raw.githubusercontent.com/swaponmahmud/cloudcore-media-player/main/themes/catalog.json";
    internal static LookPalette[] Parse(byte[] bytes)
    {
        if(bytes.Length>65536) throw new InvalidDataException();
        var list=JsonSerializer.Deserialize<LookPalette[]>(bytes,new JsonSerializerOptions
        {
            MaxDepth=3,AllowDuplicateProperties=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        });
        if (list==null || list.Length is 0 or >48 || list.Any(x=>x==null || string.IsNullOrWhiteSpace(x.Name) ||
            x.Name.Length>36 || x.Name.Any(char.IsControl) || !CustomTheme.IsColor(x.Accent) ||
            !CustomTheme.IsColor(x.Chrome) || !CustomTheme.IsColor(x.Backdrop) || !CustomTheme.IsColor(x.Glow)))
            throw new InvalidDataException("Invalid theme catalog.");
        return list;
    }
    internal static async Task<LookPalette[]> Download(CancellationToken token)
    {
        using var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
        { Timeout=TimeSpan.FromSeconds(12), MaxResponseContentBufferSize=65536 };
        using var response=await client.GetAsync(Endpoint,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
    }
}
