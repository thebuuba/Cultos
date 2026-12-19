using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Culto.Desktop.Services;

public sealed partial class PowerPointPresentation
{
    private const int Srccopy = 0x00CC0020;

    public bool IsPaused => _isPaused;

    /// <summary>
    /// Captures the live slideshow window directly into a frozen in-memory WPF BitmapSource (~5-12 ms,
    /// zero disk I/O and zero PNG encoding). When the show is visible on HDMI, BitBlt reads directly from
    /// the desktop compositor without forcing PowerPoint to redraw or flicker.
    /// </summary>
    public BitmapSource? CaptureTransitionBitmap(bool captureFromScreen)
    {
        if (!IsRunning || !GetClientRect(Handle, out var bounds) || bounds.Right <= 0 || bounds.Bottom <= 0)
            return null;

        int width = bounds.Right;
        int height = bounds.Bottom;
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        bool captured = false;

        if (captureFromScreen && GetWindowRect(Handle, out var screenRect)
            && screenRect.Right > screenRect.Left && screenRect.Bottom > screenRect.Top)
        {
            var screenDc = GetDC(IntPtr.Zero);
            if (screenDc != IntPtr.Zero)
            {
                try
                {
                    using var graphics = Graphics.FromImage(bitmap);
                    var destDc = graphics.GetHdc();
                    try
                    {
                        captured = BitBlt(destDc, 0, 0, width, height, screenDc, screenRect.Left, screenRect.Top, Srccopy);
                    }
                    finally { graphics.ReleaseHdc(destDc); }
                }
                finally { ReleaseDC(IntPtr.Zero, screenDc); }
            }
        }

        if (!captured || IsAllBlackSample(bitmap))
        {
            using var graphics = Graphics.FromImage(bitmap);
            var dc = graphics.GetHdc();
            try { captured = PrintWindow(Handle, dc, 3); }
            finally { graphics.ReleaseHdc(dc); }
        }

        if (!captured || IsAllBlackSample(bitmap)) return null;

        var hBitmap = bitmap.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally { DeleteObject(hBitmap); }
    }

    public void ExportTransitionFrame(int slide, string path)
    {
        // Capture the owned slideshow's current builds/media when available.
        // A not-yet-started show uses Office's full-resolution slide export.
        if (IsRunning && slide == SlideIndex && GetClientRect(Handle, out var bounds)
            && bounds.Right > 0 && bounds.Bottom > 0)
        {
            using var bitmap = new Bitmap(bounds.Right, bounds.Bottom, PixelFormat.Format32bppRgb);
            bool captured;
            using (var graphics = Graphics.FromImage(bitmap))
            {
                var dc = graphics.GetHdc();
                try
                {
                    captured = PrintWindow(Handle, dc, 3);
                }
                finally { graphics.ReleaseHdc(dc); }
            }
            if (captured && !IsAllBlackSample(bitmap))
            { bitmap.Save(path, ImageFormat.Png); return; }
        }
        ExportSlidePreview(slide, path, 1280, 720);
    }

    private static bool IsAllBlackSample(Bitmap bitmap)
    {
        int black = Color.Black.ToArgb();
        for (int i = 0; i < 9; i++)
        {
            if (bitmap.GetPixel(bitmap.Width * (i % 3 + 1) / 4, bitmap.Height * (i / 3 + 1) / 4).ToArgb() != black)
                return false;
        }
        return true;
    }

    [StructLayout(LayoutKind.Sequential)] private struct FrameRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out FrameRect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out FrameRect rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height, IntPtr hdcSrc, int xSrc, int ySrc, int rop);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr hObject);
}
