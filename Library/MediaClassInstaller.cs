using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

// Only the standard Win32 class mapping is edited. The Shell decides the
// effective handler and may prefer a user's explicit selection over this hint.
internal static class MediaClassInstaller
{
    internal interface IClasses
    {
        string? Read(string extension);
        void Write(string extension, string? value);
        bool Previous(string extension, out string? value);
        void Remember(string extension, string? value);
        void Forget(string extension);
    }

    private sealed class UserClasses : IClasses
    {
        private const string Backup = @"Software\CloudCoreSoft\CC Player\PreviousMediaClasses";
        private const string Classes = @"Software\Classes\";
        public string? Read(string extension)
        {
            using var file = Registry.CurrentUser.OpenSubKey(Classes + extension);
            if (file == null || file.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null)
                return null;
            // Do not rewrite nonstandard or expandable entries as ordinary strings.
            if (file.GetValueKind("") != RegistryValueKind.String)
                throw new IOException("Unsupported file class value.");
            return (string?)file.GetValue("");
        }

        public void Write(string extension, string? value)
        {
            if (value == null)
            {
                using var file = Registry.CurrentUser.OpenSubKey(Classes + extension, true);
                file?.DeleteValue("", false);
            }
            else
            {
                using var file = Registry.CurrentUser.CreateSubKey(Classes + extension);
                file.SetValue("", value, RegistryValueKind.String);
            }
        }

        public bool Previous(string extension, out string? value)
        {
            value = null;
            using var saved = Registry.CurrentUser.OpenSubKey(Backup);
            if (saved?.GetValue(extension, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string data) return false;
            // Distinguish a missing default from an explicitly empty one.
            if (data == "-") return true;
            if (!data.StartsWith('+')) return false;
            value = data[1..];
            return true;
        }

        public void Remember(string extension, string? value)
        {
            using var saved = Registry.CurrentUser.CreateSubKey(Backup);
            saved.SetValue(extension, value == null ? "-" : "+" + value, RegistryValueKind.String);
        }

        public void Forget(string extension)
        {
            using var saved = Registry.CurrentUser.OpenSubKey(Backup, true);
            saved?.DeleteValue(extension, false);
        }
    }

    internal static int Apply(IClasses classes, bool install)
    {
        int errors = 0;
        void Assign(string ext, string progId)
        {
            try
            {
                var current = classes.Read(ext);
                bool ours = string.Equals(current, progId, StringComparison.OrdinalIgnoreCase);
                if (install)
                {
                    if (ours) return;
                    classes.Remember(ext, current);
                    classes.Write(ext, progId);
                }
                else if (classes.Previous(ext, out var previous))
                {
                    // A player installed after us may have claimed this extension.
                    if (ours) classes.Write(ext, previous);
                    classes.Forget(ext);
                }
            }
            catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
            {
                // An inaccessible extension does not block the rest or an uninstall.
                errors++;
            }
        }
        foreach (var ext in MediaFiles.AudioExtensions) Assign(ext, "CloudCoreMediaPlayer.Audio");
        foreach (var ext in MediaFiles.VideoExtensions) Assign(ext, "CloudCoreMediaPlayer.Video");
        return errors;
    }

    [DllImport("kernel32.dll")]
    private static extern int WTSGetActiveConsoleSessionId();
    [DllImport("wtsapi32.dll", ExactSpelling=true)]
    private static extern bool WTSQuerySessionInformationW(nint server, int session, int info, out nint result, out int bytes);
    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(nint result);
    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int change, uint flags, nint first, nint second);

    private static string SessionValue(int session, int info)
    {
        if (!WTSQuerySessionInformationW(0,session,info,out var text,out var bytes)) return "";
        try { return bytes > 2 ? Marshal.PtrToStringUni(text) ?? "" : ""; }
        finally { WTSFreeMemory(text); }
    }

    internal static bool InteractiveUser()
    {
        using var process = Process.GetCurrentProcess();
        using var user = WindowsIdentity.GetCurrent();
        if (user.IsSystem || user.IsAnonymous || !user.IsAuthenticated) return false;
        // MSI may host an impersonated action outside the desktop session.
        // A console match is only a check: no other hive or token is opened.
        int session = process.SessionId == 0 ? WTSGetActiveConsoleSessionId() : process.SessionId;
        if (session <= 0) return false;
        var name = SessionValue(session, 5); // WTSUserName
        var domain = SessionValue(session, 7); // WTSDomainName
        return name.Length != 0 && domain.Length != 0 &&
            string.Equals(user.Name, domain + "\\" + name, StringComparison.OrdinalIgnoreCase);
    }

    internal static int Run(bool install)
    {
        try
        {
            // Never target a separate admin's profile when UAC uses alternate credentials.
            var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "CloudCoreSoft", "Cloud Core Media Player", "CloudCoreMediaPlayer.exe");
            if (!string.Equals(expected, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
                || !InteractiveUser() || (install && !FileAssociations.Registered())) return 2;
            int errors = Apply(new UserClasses(), install);
            if (!install) ExplorerVideo.Change(false);
            SHChangeNotify(0x08000000, 0, 0, 0); // SHCNE_ASSOCCHANGED
            return errors == 0 ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception or IdentityNotMappedException)
        { return 1; }
    }
}
