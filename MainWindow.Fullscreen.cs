using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private WindowState _previousState;
    private ResizeMode _previousResize;
    private WindowChrome? _previousChrome;
    private bool _previousTopmost;
    private FullscreenDisplay.Bounds _windowBounds;
    private bool _refitPending;
    private bool PlayingVideo => _active && _music == false && _engine?.HasVideo == true;

    private void InitializeDisplay(object? sender, EventArgs e)
    {
        ((HwndSource)PresentationSource.FromVisual(this)).AddHook(DisplayMessage);
        Activated += (_, _) => RefitFullscreen();
        Deactivated += (_, _) => { if (_fullscreen) Topmost = _previousTopmost; };
        LocationChanged += (_, _) => RefitFullscreen();
    }

    private nint DisplayMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int systemCommand = 0x0112, maximize = 0xF030, displayChanged = 0x007E, dpiChanged = 0x02E0;
        if (message == systemCommand && (wParam & 0xFFF0) == maximize && !_fullscreen && PlayingVideo)
        {
            // Native title-bar double-click and the system menu use SC_MAXIMIZE.
            handled = true;
            ToggleFull();
        }
        else if (message is displayChanged or dpiChanged) RefitFullscreen();
        return 0;
    }

    private void RefitFullscreen()
    {
        if (!_fullscreen || _refitPending) return;
        _refitPending = true;
        Dispatcher.InvokeAsync(() =>
        {
            _refitPending = false;
            if (!_fullscreen || !IsVisible || WindowState == WindowState.Minimized) return;
            var hwnd = new WindowInteropHelper(this).Handle;
            var bounds = FullscreenDisplay.MonitorBounds(hwnd);
            if (FullscreenDisplay.GetWindowRect(hwnd, out var current) && !current.Equals(bounds))
                FullscreenDisplay.Place(hwnd, bounds);
            if (IsActive) MarkFullscreen(hwnd);
        }, DispatcherPriority.Loaded);
    }

    private void MarkFullscreen(nint hwnd)
    {
        // Some Windows shells do not implement the taskbar API. Only keep
        // the active fullscreen player above the taskbar on those systems.
        bool marked = FullscreenDisplay.Mark(hwnd, true);
        Topmost = _previousTopmost || (!marked && IsActive && IsVisible);
    }

    private void ToggleFull()
    {
        CancelClick();
        if (_pictureInPicture) ExitPictureInPicture();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        if (_fullscreen) RestorePlayer(hwnd);
        else
        {
            // Choose the monitor before normalizing a maximized window.
            var monitor = FullscreenDisplay.MonitorBounds(hwnd);
            if (!monitor.Valid) return;
            _previousState = WindowState;
            _previousResize = ResizeMode;
            _previousTopmost = Topmost;
            _previousChrome = WindowChrome.GetWindowChrome(this);
            _listWasOpen = Playlist.Visibility == Visibility.Visible;
            WindowState = WindowState.Normal;
            if (!FullscreenDisplay.GetWindowRect(hwnd, out _windowBounds))
            {
                WindowState = _previousState;
                return;
            }
            _fullscreen = true;
            SetList(false);
            WindowChrome.SetWindowChrome(this, null);
            ResizeMode = ResizeMode.NoResize;
            SetSkinMinimum();
            Frame.Padding = new Thickness(0);
            LayoutSkin();
            if (FullscreenDisplay.Place(hwnd, monitor))
                MarkFullscreen(hwnd);
            else RestorePlayer(hwnd);
        }
        FullButton.Content = _fullscreen ? "\uE73F" : "\uE740";
        Reveal();
    }

    private void RestorePlayer(nint hwnd)
    {
        _fullscreen = false;
        Topmost = _previousTopmost;
        WindowState = WindowState.Normal;
        ResizeMode = _previousResize;
        WindowChrome.SetWindowChrome(this, _previousChrome);
        _previousChrome = null;
        SetSkinMinimum();
        FullscreenDisplay.Place(hwnd, _windowBounds);
        WindowState = _previousState;
        SetList(_listWasOpen);
        LayoutSkin();
        FullscreenDisplay.Mark(hwnd, false);
    }
}
