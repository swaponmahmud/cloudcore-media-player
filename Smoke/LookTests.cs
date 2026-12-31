using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    private static void TestLook(MainWindow home,string dir)
    {
        home.SetModern(true);
        Check(home.SkinId=="modern" && home.Landscape.Palette==Scenery.Day &&
            home.WelcomeTitle.Foreground==Brushes.Black,"light player and contrast");
        home.SetModern(false);
        Check(home.SkinId=="modern" && home.Landscape.Palette==Scenery.Night &&
            home.WelcomeTitle.Foreground==Brushes.White,"dark player and contrast");
        const string catalog="""
            [{"Name":"Test","Accent":"#164BFF","Chrome":"#111111","Backdrop":"#001234","Glow":"#147890"}]
            """;
        Check(LookPalette.Parse(Encoding.UTF8.GetBytes(catalog)).Single().Colors.Glow=="#147890" &&
            LookPalette.Included.Length>=4,"bundled and online palettes");
        try { LookPalette.Parse(Encoding.UTF8.GetBytes(catalog.Replace("#147890","url"))); throw new Exception("Bad theme accepted"); }
        catch(InvalidDataException) { }
        var image=BitmapSource.Create(275,116,96,96,PixelFormats.Bgr24,null,new byte[828*116],828);
        var png=Path.Combine(dir,"wallpaper.png");
        LookSettings.SaveImage(image,png);
        Check(LookSettings.ReadImage(png) is { IsFrozen:true, PixelWidth:275 },"wallpaper is loaded and detached");
        var style=Path.Combine(dir,"designer.json");
        var design=CustomTheme.Dusk with {
            Layout="Top",Alignment="Right",PhotoStrength=60,TitleSize=34,FitPhoto=true,
            PhotoKey="2147903f032d4dcaa272af96aa026ad2"
        };
        design.Save(style);
        Check(CustomTheme.Load(style)==design,"layout, text and photo settings persist");
        try { (design with { PhotoKey="../external" }).Save(style); throw new Exception("Invalid designer photo accepted"); }
        catch(InvalidDataException) { }
        home.PaintTheme(design,image);
        home.UpdateLayout();
        Check(Grid.GetRow(home.Controls)==1 && Grid.GetRow(home.PictureArea)==2 &&
            home.WelcomeTitle.HorizontalAlignment==System.Windows.HorizontalAlignment.Right &&
            home.WelcomeTitle.FontSize==34 && home.DesignerPhoto.Source==image && home.DesignerPhoto.Opacity==.6 &&
            home.DesignerPhoto.Stretch==Stretch.Uniform,"live skin layout and fitted photo");
        home.PaintTheme(design with { Layout="Compact",Alignment="Center" });
        Check(Grid.GetRow(home.Controls)==2 && home.Transport.Height==42 && home.DesignerPhoto.Source==null,
            "compact transport returns to bottom");
        home.PreviewSkins(new("gold","gold"));
        home.UpdateLayout();
        Check(home.SkinId=="gold" && home.Landscape.Palette==Scenery.Gold && home.Transport.Height==50 &&
            home.MediaCenterButton.IsVisible && home.InfoButton.IsVisible,"premium skin keeps Media Center and About");
        home.PreviewSkins(new());
        home.UpdateLayout();
        Check(home.Landscape.Palette==Scenery.Night && home.WelcomeTitle.FontSize==40 &&
            Grid.GetRow(home.PictureArea)==1,"reset designer layout");
        using var stream=new MemoryStream();
        using(var archive=new ZipArchive(stream,ZipArchiveMode.Create,true))
        {
            using var bmp=new MemoryStream();
            var encoder=new BmpBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            encoder.Save(bmp);
            using var entry=archive.CreateEntry("skin/MAIN.BMP").Open();
            entry.Write(bmp.ToArray());
        }
        var data=stream.ToArray();
        var selected="";
        var deck=new ArchiveDeck(WinampArchive.Read(data),(id,_)=>selected=id);
        deck.Activate("pause");
        Check(selected=="pause" && deck.Children.OfType<Border>().Any(x=>AutomationProperties.GetName(x)=="Seek") &&
            deck.Children.OfType<Border>().Any(x=>AutomationProperties.GetName(x)=="Volume"),"WSZ transport, timeline and volume");
        home.InstallArchive(data);
        home.UpdateLayout();
        Check(home.SkinId=="wsz" && home.MusicArt.Child is ArchiveDeck && home.MusicArt.IsVisible,
            "classic skin loaded from bounded Winamp archive");
        try { home.InstallArchive([1,2,3]); throw new Exception("Bad archive accepted"); }
        catch(InvalidDataException) { Check(home.SkinId=="wsz","bad skin retains active player"); }
        home.PreviewSkins(new());
        home.UpdateLayout();
    }
}
