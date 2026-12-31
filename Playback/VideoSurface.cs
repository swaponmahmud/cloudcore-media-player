using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace CloudCoreMediaPlayer;

public sealed class VideoSurface : HwndHost
{
    // Give VLC a stable child window. Disable native input so WPF handles shortcuts and clicks.
    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        const uint style = 0x40000000 | 0x10000000 | 0x08000000 | 0x02000000 | 0x04000000 | 0x04;
        var hwnd = CreateWindowExW(0, "static", "", style, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
        if (hwnd == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return new HandleRef(this, hwnd);
    }
    protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint extended, string name, string title, uint style,
        int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);
}
