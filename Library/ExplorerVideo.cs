using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

// Opt-in only. Reuse the Windows video provider, never register code in Explorer.
internal static class ExplorerVideo
{
    private const string Slot=@"\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}";
    private const string Provider="{9DBD2C50-62AD-11D0-B806-00C04FD706EC}";
    private const string Owner=@"Software\CloudCoreSoft\CC Player\VideoThumbnails";
    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int id,uint flags,nint a,nint b);
    internal static bool Enabled
    {
        get
        {
            try { using var state=Registry.CurrentUser.OpenSubKey(Owner); return state?.ValueCount>0; }
            catch(Exception) { return false; }
        }
    }
    internal static int Change(bool enable)
    {
        if(enable)
        {
            using var cls=Registry.LocalMachine.OpenSubKey(@"Software\Classes\CLSID\"+Provider+@"\InprocServer32");
            if(cls?.GetValue("") is not string dll || !File.Exists(dll))
                throw new IOException("Windows video thumbnails are unavailable.");
        }
        using var state=enable ? Registry.CurrentUser.CreateSubKey(Owner) : Registry.CurrentUser.OpenSubKey(Owner,true);
        if(state==null) return 0;
        int changed=0;
        foreach(string ext in MediaFiles.VideoExtensions)
        {
            string relative=ext+Slot;
            if(enable)
            {
                using var inherited=Registry.ClassesRoot.OpenSubKey(relative);
                using var byType=Registry.ClassesRoot.OpenSubKey(@"SystemFileAssociations\"+relative);
                if(inherited!=null || byType!=null) continue;
                using var target=Registry.CurrentUser.CreateSubKey(@"Software\Classes\"+relative);
                if(target.GetValue("")!=null) continue;
                state.SetValue(ext,Provider);
                target.SetValue("",Provider);
                changed++;
            }
            else if(state.GetValue(ext) as string==Provider)
            {
                using var target=Registry.CurrentUser.OpenSubKey(@"Software\Classes\"+relative,true);
                if(target?.GetValue("") as string==Provider)
                { target.DeleteValue("",false); changed++; }
                state.DeleteValue(ext,false);
            }
        }
        if(changed>0) SHChangeNotify(0x08000000,0,0,0);
        return changed;
    }
}
