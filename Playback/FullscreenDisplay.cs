using System.Runtime.InteropServices;

namespace CloudCoreMediaPlayer;

// Screen pixels throughout. WPF dimensions are logical units and cannot be
// multiplied by the primary display's scale factor on a mixed-DPI desktop.
internal static class FullscreenDisplay
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Bounds
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public readonly bool Valid => Width > 0 && Height > 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Bounds Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(nint hwnd, out Bounds bounds);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);

    internal static Bounds MonitorBounds(nint hwnd)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        const uint nearest = 2;
        return GetMonitorInfoW(MonitorFromWindow(hwnd, nearest), ref info) ? info.Monitor : default;
    }

    internal static bool Place(nint hwnd, Bounds bounds)
    {
        const uint noZOrder = 0x4, noActivate = 0x10, frameChanged = 0x20;
        return bounds.Valid && SetWindowPos(hwnd, 0, bounds.Left, bounds.Top, bounds.Width, bounds.Height,
            noZOrder | noActivate | frameChanged);
    }

    [ComImport, Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    private class TaskbarList { }

    [ComImport, Guid("602D4995-B13A-429B-A66E-1935E44F4317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList2
    {
        [PreserveSig] int HrInit();
        void AddTab(nint hwnd);
        void DeleteTab(nint hwnd);
        void ActivateTab(nint hwnd);
        void SetActiveAlt(nint hwnd);
        [PreserveSig] int MarkFullscreenWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool full);
    }

    // Let Explorer manage stacking while the player is in the foreground.
    // Never hide the system taskbar or make the player permanently topmost.
    internal static bool Mark(nint hwnd, bool full)
    {
        ITaskbarList2? taskbar = null;
        try
        {
            taskbar = (ITaskbarList2)new TaskbarList();
            return taskbar.HrInit() >= 0 && taskbar.MarkFullscreenWindow(hwnd, full) >= 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or NotImplementedException)
        {
            // A shell other than Explorer can still recognize the borderless window.
            return false;
        }
        finally { if (taskbar != null) Marshal.ReleaseComObject(taskbar); }
    }
}
