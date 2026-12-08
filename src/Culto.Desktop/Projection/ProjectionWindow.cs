using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Culto.Desktop.Projection;

public sealed class ProjectionWindow : Window
{
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint GwHwndPrev = 3;
    private const uint MonitorDefaultToNearest = 2;
    private static readonly IntPtr HwndTopMost = new(-1);

    private readonly DispatcherTimer _topmostGuard;
    private bool _lockTopmost;

    /// <summary>When true (HDMI fullscreen), enforces TOPMOST above external Windows apps (WinRAR, Photos, etc.).</summary>
    public bool LockTopmost
    {
        get => _lockTopmost;
        set
        {
            _lockTopmost = value;
            Topmost = value;
            if (value && IsVisible) { _topmostGuard.Start(); EnsureTopmost(); }
            else _topmostGuard.Stop();
        }
    }

    /// <summary>Optional native overlay HWND (e.g. live PowerPoint screenClass) permitted directly above this shield.</summary>
    public IntPtr AllowedOverlayHandle { get; set; }

    public ProjectionWindow(ProjectionSurface surface, bool pauseOnClose = true)
    {
        Title = "CultoPro — salida de congregación";
        Content = surface;
        Background = Brushes.Black;
        ShowInTaskbar = false;
        ShowActivated = false;
        Width = 960;
        Height = 600;
        _topmostGuard = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(600) };
        _topmostGuard.Tick += (_, _) => EnforceTopmostIfObscured();
        IsVisibleChanged += (_, _) =>
        {
            if (_lockTopmost && IsVisible) { _topmostGuard.Start(); EnsureTopmost(); }
            else _topmostGuard.Stop();
        };
        SourceInitialized += (_, _) => { if (_lockTopmost) EnsureTopmost(); };
        Closed += (_, _) =>
        {
            _topmostGuard.Stop();
            if (pauseOnClose) surface.SetPaused(true);
        };
    }

    public void EnsureTopmost()
    {
        if (!_lockTopmost || !IsVisible) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var overlay = AllowedOverlayHandle;
        if (overlay != IntPtr.Zero && IsWindow(overlay))
        {
            // Keep both the live PowerPoint show AND this full-screen shield in the TOPMOST band
            // so neither the Windows desktop nor any external app can ever appear on the projector.
            SetWindowPos(overlay, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            SetWindowPos(handle, overlay, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
        else
        {
            SetWindowPos(handle, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
    }

    private void EnforceTopmostIfObscured()
    {
        if (!_lockTopmost || !IsVisible) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var overlay = AllowedOverlayHandle;
        var topGuard = overlay != IntPtr.Zero && IsWindow(overlay) ? overlay : handle;
        var myMonitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        if (myMonitor == IntPtr.Zero) return;

        // Walk windows above our top projector surface; if any visible foreign window overlaps the
        // projector monitor (e.g. WinRAR image viewer, Photos, Explorer), immediately reassert TOPMOST.
        var cursor = GetWindow(topGuard, GwHwndPrev);
        for (var guard = 0; cursor != IntPtr.Zero && guard < 64; guard++, cursor = GetWindow(cursor, GwHwndPrev))
        {
            if (cursor == handle || cursor == overlay || !IsWindowVisible(cursor)) continue;
            if (!GetWindowRect(cursor, out var rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top) continue;
            if (MonitorFromWindow(cursor, MonitorDefaultToNearest) == myMonitor)
            {
                EnsureTopmost();
                return;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out NativeRect rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
