using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

internal static partial class Native
{
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
    internal static extern void libvlc_video_set_crop_geometry(nint player, [MarshalAs(UnmanagedType.LPUTF8Str)] string? value);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
    internal static extern nint libvlc_video_get_crop_geometry(nint player);
}

public sealed partial class PlaybackEngine
{
    internal (int Width,int Height) FrameSize =>
        Native.libvlc_video_get_size(Player,0,out uint w,out uint h)==0 ? ((int)w,(int)h) : default;

    internal void Crop(string? geometry) => Native.libvlc_video_set_crop_geometry(Player,geometry);
    internal string CropGeometry
    {
        get
        {
            nint result=Native.libvlc_video_get_crop_geometry(Player);
            if (result==0) return "";
            try { return Marshal.PtrToStringUTF8(result) ?? ""; }
            finally { Native.FreeAudioTag(result); }
        }
    }
}

internal readonly record struct PictureTrim(double Left, double Top, double Right, double Bottom)
{
    internal bool Valid => Left is >=0 and <=.45 && Top is >=0 and <=.45 &&
        Right is >=0 and <=.45 && Bottom is >=0 and <=.45 && Left+Right<=.8 && Top+Bottom<=.8;

    internal string? Geometry(int width, int height)
    {
        if (!Valid || width<4 || height<4 || this==default) return null;
        static int Even(int n,double ratio) => (int)Math.Round(n*ratio/2)*2;
        int x=Even(width,Left), y=Even(height,Top);
        int w=width-x-Even(width,Right), h=height-y-Even(height,Bottom);
        return w>=2 && h>=2 ? FormattableString.Invariant($"{w}x{h}+{x}+{y}") : null;
    }

    // Treat a row/column as picture only when enough pixels exceed the compressed black floor.
    // Ignore the outer tenth of the perpendicular axis so pillarboxes don't mask letterboxes.
    internal static PictureTrim? Measure(BitmapSource frame)
    {
        int w=frame.PixelWidth, h=frame.PixelHeight;
        if (w<32 || h<32 || w>512 || h>512 || frame.Format!=PixelFormats.Bgr32) return null;
        byte[] buffer=new byte[w*h*4];
        frame.CopyPixels(buffer,w*4,0);
        bool Bright(int x,int y)
        {
            int i=(y*w+x)*4;
            return buffer[i]*29 + buffer[i+1]*150 + buffer[i+2]*77 > 25*256;
        }
        int signal=0;
        for(int y=h/4;y<3*h/4;y++)
            for(int x=w/4;x<3*w/4;x++)
                if(Bright(x,y)) signal++;
        if(signal < w*h/28) return null;

        int Border(bool row,bool reverse)
        {
            int lines=row?h:w, count=row?w:h;
            for(int edge=0;edge<lines/3;edge++)
            {
                int line=reverse ? lines-edge-1 : edge;
                int light=0;
                for(int p=count/10;p<count-count/10;p++)
                    if(row ? Bright(p,line) : Bright(line,p)) light++;
                if(light>=Math.Max(2,count/24)) return edge;
            }
            return 0;
        }
        static double Matching(int a,int b,int size) =>
            Math.Min(a,b)>=2 && Math.Abs(a-b)<=Math.Max(2,size/30) ? Math.Min(a,b)/(double)size : 0;
        double horizontal=Matching(Border(false,false),Border(false,true),w);
        double vertical=Matching(Border(true,false),Border(true,true),h);
        return new(horizontal,vertical,horizontal,vertical);
    }

    internal static PictureTrim Consensus(IReadOnlyList<PictureTrim> frames)
    {
        if(frames.Count<2) return default;
        static double Stable(IEnumerable<double> values)
        {
            var sorted=values.Order().ToArray();
            for(int i=1;i<sorted.Length;i++)
                if(sorted[i-1]>0 && sorted[i]-sorted[i-1]<=.025) return sorted[i-1];
            return 0;
        }
        double h=Stable(frames.Select(f=>f.Left)),v=Stable(frames.Select(f=>f.Top));
        return new(h,v,h,v);
    }
}
