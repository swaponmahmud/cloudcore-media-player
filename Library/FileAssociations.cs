using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

internal static class FileAssociations
{
    private const string Capabilities = @"SOFTWARE\CloudCoreSoft\Cloud Core Media Player\Capabilities";
    private const uint AssocStrProgId = 20;

    // Optional manual override in Settings. The setup flow never opens this page.
    internal static bool OpenDefaults(Action<System.Diagnostics.ProcessStartInfo>? start = null)
    {
        try
        {
            var info = new System.Diagnostics.ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true };
            if (start != null) start(info);
            else System.Diagnostics.Process.Start(info)?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        { return false; }
    }

    // Query the effective shell handler, including user choices made via Open with.
    [DllImport("shlwapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int AssocQueryStringW(uint flags, uint query, string association,
        string? extra, [Out] StringBuilder result, ref uint size);

    internal static bool Registered()
    {
        try
        {
            using var apps = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\RegisteredApplications");
            if (!string.Equals(apps?.GetValue("Cloud Core Media Player") as string,
                Capabilities, StringComparison.OrdinalIgnoreCase)) return false;
            using var formats = Registry.LocalMachine.OpenSubKey(Capabilities + @"\FileAssociations");
            bool Has(IReadOnlyList<string> list, string kind) => list.All(ext => string.Equals(
                formats?.GetValue(ext) as string, "CloudCoreMediaPlayer." + kind, StringComparison.OrdinalIgnoreCase));
            return Has(MediaFiles.AudioExtensions, "Audio") && Has(MediaFiles.VideoExtensions, "Video")
                && Has(MediaFiles.PlaylistExtensions, "Playlist");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        { return false; }
    }

    internal static bool IsOurs(string progId) => progId.ToUpperInvariant() is
        "CLOUDCOREMEDIAPLAYER.AUDIO" or "CLOUDCOREMEDIAPLAYER.VIDEO" or "CLOUDCOREMEDIAPLAYER.PLAYLIST"
        or @"APPLICATIONS\CLOUDCOREMEDIAPLAYER.EXE";

    internal static HashSet<string> CurrentDefaults()
    {
        var defaults = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var buffer = new StringBuilder(512);
        foreach (string ext in MediaFiles.AudioExtensions.Concat(MediaFiles.VideoExtensions).Concat(MediaFiles.PlaylistExtensions))
        {
            buffer.Clear();
            uint size = (uint)buffer.Capacity;
            if (AssocQueryStringW(0, AssocStrProgId, ext, null, buffer, ref size) == 0 && IsOurs(buffer.ToString()))
                defaults.Add(ext);
        }
        return defaults;
    }
}
