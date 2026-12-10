using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Culto.Core;

namespace Culto.Desktop.Projection;

internal sealed partial class TransitionVisualEngine
{
    private static BitmapSource? _bundledDarkLogo;
    private static BitmapSource? _bundledLightLogo;

    private StopMotionLayerVisual _stopMotionHost = null!;

    private void InitializeStopMotionVisuals()
    {
        _stopMotionHost = new StopMotionLayerVisual
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        OverlayRoot.Children.Add(_stopMotionHost);
    }

    private void HideStopMotionOverlay()
    {
        if (_stopMotionHost is not null) _stopMotionHost.Visibility = Visibility.Collapsed;
    }

    private void ApplyStopMotionLogos(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height,
        TransitionOptions allOptions, string? workspaceLogoPath)
    {
        var opt = allOptions.StopMotion;
        double durSec = Math.Max(0.25, allOptions.DurationMilliseconds / 1000.0);
        int totalSteps = Math.Max(6, (int)Math.Round(opt.Fps * durSec));
        int stepIdx = Math.Min(totalSteps, (int)Math.Floor(progress * totalSteps));
        double q = progress >= 0.999 ? 1.0 : progress <= 0.001 ? 0.0 : (double)stepIdx / totalSteps;
        double cut = opt.CutPointPercent / 100.0;

        outgoing.Opacity = q < cut ? 1 : 0;
        incoming.Opacity = 1;
        outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;

        if (q <= 0 || q >= 1)
        {
            _stopMotionHost.Visibility = Visibility.Collapsed;
            return;
        }

        _stopMotionHost.Visibility = Visibility.Visible;
        var darkImg = GetBundledEmblem(dark: true);
        var lightImg = GetBundledEmblem(dark: false);
        BitmapSource? customImg = null;
        if (opt.LogoStyle == "Custom")
            customImg = TryLoadLogo(opt.CustomLogoPath) ?? TryLoadLogo(workspaceLogoPath) ?? lightImg;

        _stopMotionHost.Update(width, height, q, cut, stepIdx, opt, darkImg, lightImg, customImg);
    }

    private static BitmapSource? GetBundledEmblem(bool dark)
    {
        ref var cache = ref (dark ? ref _bundledDarkLogo : ref _bundledLightLogo);
        if (cache is not null) return cache;

        var fileName = dark ? "logo-stopmotion-dark.png" : "logo-stopmotion-light.png";
        try
        {
            var packUri = new Uri($"pack://application:,,,/CultoStudio;component/Assets/Transitions/{fileName}", UriKind.Absolute);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 384;
            bmp.UriSource = packUri;
            bmp.EndInit();
            bmp.Freeze();
            cache = bmp;
            return cache;
        }
        catch (Exception)
        {
            // Fallback for headless test hosts without WPF pack resource registration.
            var diskPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Transitions", fileName);
            cache = TryLoadLogo(diskPath);
            return cache;
        }
    }

    private sealed class StopMotionLayerVisual : FrameworkElement
    {
        private sealed record Stamp(double Nx, double Ny, double SizeFrac, double AngleDeg, int Variant, double Order, double ExitOrder, int JitterSeed, bool Hero);

        private static readonly SolidColorBrush ShadowBrush = CreateFrozenBrush(Color.FromArgb(105, 0, 0, 0));

        private double _w, _h, _q, _cut;
        private int _stepIdx = -1;
        private StopMotionLogoOptions? _opt;
        private BitmapSource? _darkImg, _lightImg, _customImg;
        private List<Stamp> _stamps = [];
        private int _stampsCount = -1;
        private string _stampsPattern = "";

        private string? _cachedBgColor;
        private LinearGradientBrush? _cachedGradBrush;
        private SolidColorBrush? _cachedStripeBrush;
        private SolidColorBrush? _cachedDotBrush;
        private double _cachedDotSpacing = -1;
        private double _cachedDotRadius = -1;
        private DrawingBrush? _cachedDotTileBrush;
        private double _cachedClipW = -1, _cachedClipH = -1;
        private RectangleGeometry? _cachedClipGeometry;

        public StopMotionLayerVisual()
        {
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        }

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public void Update(double width, double height, double q, double cut, int stepIdx, StopMotionLogoOptions opt,
            BitmapSource? darkImg, BitmapSource? lightImg, BitmapSource? customImg)
        {
            bool changed = _stepIdx != stepIdx
                || Math.Abs(_w - width) > 0.5 || Math.Abs(_h - height) > 0.5
                || _opt != opt
                || !ReferenceEquals(_customImg, customImg);
            if (!changed) return;

            _w = width; _h = height; _q = q; _cut = cut; _stepIdx = stepIdx;
            _opt = opt; _darkImg = darkImg; _lightImg = lightImg; _customImg = customImg;

            if (_stampsCount != opt.LogoCount || _stampsPattern != opt.Pattern)
            {
                _stamps = BuildStamps(opt.LogoCount, opt.Pattern);
                _stampsCount = opt.LogoCount;
                _stampsPattern = opt.Pattern;
            }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_opt is null || _w < 1 || _h < 1 || _q <= 0 || _q >= 1) return;

            double fillFrac, bgAlpha;
            if (_q <= _cut)
            {
                fillFrac = Math.Min(1.0, _q / Math.Max(0.1, _cut * 0.90));
                bgAlpha = Math.Min(1.0, Math.Pow(_q / Math.Max(0.1, _cut * 0.72), 1.35));
            }
            else
            {
                double outNorm = (_q - _cut) / Math.Max(0.1, 1.0 - _cut);
                fillFrac = Math.Max(0.0, 1.0 - Math.Max(0.0, (outNorm - 0.08) / 0.92));
                bgAlpha = Math.Max(0.0, 1.0 - Math.Pow(Math.Max(0.0, (outNorm - 0.12) / 0.72), 1.3));
            }

            if (_cachedClipGeometry is null || Math.Abs(_cachedClipW - _w) > 0.5 || Math.Abs(_cachedClipH - _h) > 0.5)
            {
                _cachedClipW = _w;
                _cachedClipH = _h;
                _cachedClipGeometry = new RectangleGeometry(new Rect(0, 0, _w, _h));
                _cachedClipGeometry.Freeze();
            }

            dc.PushClip(_cachedClipGeometry);
            try
            {
                DrawMovingBackdrop(dc, bgAlpha);
                DrawLogoStamps(dc, fillFrac);
            }
            finally
            {
                dc.Pop();
            }
        }

        private void EnsureBackdropBrushes(string backgroundColor)
        {
            if (_cachedGradBrush is not null && string.Equals(_cachedBgColor, backgroundColor, StringComparison.Ordinal))
                return;

            _cachedBgColor = backgroundColor;
            var baseCol = ParseColor(backgroundColor, Color.FromRgb(13, 115, 232));
            var darkCol = Color.FromRgb((byte)(baseCol.R * 0.45), (byte)(baseCol.G * 0.45), (byte)(baseCol.B * 0.52));
            bool lightTheme = (0.299 * baseCol.R + 0.587 * baseCol.G + 0.114 * baseCol.B) > 155;

            var grad = new LinearGradientBrush(baseCol, darkCol, new Point(0, 0), new Point(1, 1));
            grad.Freeze();
            _cachedGradBrush = grad;

            _cachedStripeBrush = CreateFrozenBrush(lightTheme
                ? Color.FromArgb(24, 24, 20, 14)
                : Color.FromArgb(36, 210, 235, 255));
            _cachedDotBrush = CreateFrozenBrush(lightTheme
                ? Color.FromArgb(26, 30, 24, 18)
                : Color.FromArgb(30, 255, 255, 255));
            _cachedDotTileBrush = null;
        }

        private void DrawMovingBackdrop(DrawingContext dc, double bgAlpha)
        {
            if (bgAlpha <= 0.01) return;
            EnsureBackdropBrushes(_opt!.BackgroundColor);

            dc.PushOpacity(bgAlpha);
            try
            {
                dc.DrawRectangle(_cachedGradBrush, null, new Rect(0, 0, _w, _h));

                // Stepped stop-motion moving diagonal stripes combined into one frozen geometry.
                double stripeStep = Math.Max(42, _w * 0.095);
                double stripeW = stripeStep * 0.42;
                double shift = (_stepIdx * stripeStep * 0.38) % stripeStep;
                double skew = _h * 0.36;
                var stripesGeo = new StreamGeometry();
                using (var g = stripesGeo.Open())
                {
                    for (double x = -skew - stripeStep + shift; x < _w + skew + stripeStep; x += stripeStep)
                    {
                        g.BeginFigure(new Point(x, 0), true, true);
                        g.LineTo(new Point(x + stripeW, 0), true, false);
                        g.LineTo(new Point(x + stripeW - skew, _h), true, false);
                        g.LineTo(new Point(x - skew, _h), true, false);
                    }
                }
                stripesGeo.Freeze();
                dc.DrawGeometry(_cachedStripeBrush, null, stripesGeo);

                // Stepped halftone dot grid drawn via a single tiled DrawingBrush instead of hundreds of ellipses.
                double dotSpacing = Math.Max(26, _w * 0.044);
                double dx = (_stepIdx * dotSpacing * 0.37) % dotSpacing;
                double dy = (_stepIdx * dotSpacing * 0.23) % dotSpacing;
                double r = Math.Max(2.2, dotSpacing * 0.105);

                if (_cachedDotTileBrush is null || Math.Abs(_cachedDotSpacing - dotSpacing) > 0.2 || Math.Abs(_cachedDotRadius - r) > 0.1)
                {
                    _cachedDotSpacing = dotSpacing;
                    _cachedDotRadius = r;
                    var dotDrawing = new GeometryDrawing(_cachedDotBrush, null, new EllipseGeometry(new Point(0.5, 0.5), r / dotSpacing, r / dotSpacing));
                    dotDrawing.Freeze();
                    _cachedDotTileBrush = new DrawingBrush(dotDrawing)
                    {
                        TileMode = TileMode.Tile,
                        Viewbox = new Rect(0, 0, 1, 1),
                        ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                        ViewportUnits = BrushMappingMode.Absolute,
                        Viewport = new Rect(dx, dy, dotSpacing, dotSpacing)
                    };
                }
                else
                {
                    _cachedDotTileBrush.Viewport = new Rect(dx, dy, dotSpacing, dotSpacing);
                }
                dc.DrawRectangle(_cachedDotTileBrush, null, new Rect(0, 0, _w, _h));
            }
            finally
            {
                dc.Pop();
            }
        }

        private void DrawLogoStamps(DrawingContext dc, double fillFrac)
        {
            int count = _stamps.Count;
            if (count == 0) return;
            int visibleCount = (int)Math.Round(fillFrac * count);
            if (visibleCount <= 0) return;

            double baseScale = Math.Min(_w, _h);

            for (int i = 0; i < count; i++)
            {
                bool show = _q <= _cut
                    ? (i < visibleCount)
                    : (_opt!.Pattern == "Wave" ? i >= count - visibleCount : i < visibleCount);
                if (!show) continue;

                var s = _stamps[i];
                BitmapSource? img = _opt!.LogoStyle switch
                {
                    "Custom" => _customImg ?? _lightImg,
                    "Light" => _lightImg,
                    "Dark" => _darkImg,
                    _ => s.Variant == 1 ? _lightImg : _darkImg
                };
                if (img is null) continue;

                // Deterministic stop-motion micro-boil jitter per frame
                double raw = Math.Sin((_stepIdx + 1) * 12.9898 + s.JitterSeed) * 43758.5453;
                double frac = raw - Math.Floor(raw);
                double jx = (frac - 0.5) * (_w * 0.009);
                double jy = (((frac * 17) % 1) - 0.5) * (_h * 0.015);
                double jAng = ((((frac * 31) % 1) - 0.5) * 8.0);

                // Energetic pop scale on the newest batch appearing/leaving
                bool justPopped = _q <= _cut
                    ? (i >= visibleCount - 3)
                    : (_opt.Pattern == "Wave" ? i < count - visibleCount + 3 : i >= visibleCount - 3);
                double popScale = justPopped ? 1.13 : 1.0;

                double size = baseScale * s.SizeFrac * popScale;
                double cx = s.Nx * _w + jx;
                double cy = s.Ny * _h + jy;
                double half = size * 0.5;

                // Soft paper-cutout circular shadow beneath emblem
                dc.DrawEllipse(ShadowBrush, null, new Point(cx + size * 0.032, cy + size * 0.048), half * 0.88, half * 0.88);

                dc.PushTransform(new RotateTransform(s.AngleDeg + jAng, cx, cy));
                try
                {
                    dc.DrawImage(img, new Rect(cx - half, cy - half, size, size));
                }
                finally
                {
                    dc.Pop();
                }
            }
        }

        private static List<Stamp> BuildStamps(int count, string pattern)
        {
            uint seed = 777;
            double NextRand()
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                return seed / 4294967296.0;
            }

            var list = new List<Stamp>(count);
            int cols = (int)Math.Ceiling(Math.Sqrt(count * 1.6));
            int rows = (int)Math.Ceiling((double)count / cols);

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (list.Count >= count - 1) break;
                    double nx = (c + 0.5) / cols + (NextRand() - 0.5) * 0.22;
                    double ny = (r + 0.5) / rows + (NextRand() - 0.5) * 0.24;
                    double sizeFrac = 0.30 + NextRand() * 0.23;
                    double angleDeg = (NextRand() - 0.5) * 48.0;
                    int variant = (r + c) % 2;
                    double dist = Math.Sqrt(Math.Pow(nx - 0.5, 2) + Math.Pow(ny - 0.5, 2));
                    double ang = (Math.Atan2(ny - 0.5, nx - 0.5) + Math.PI) / (Math.PI * 2);

                    double order = pattern switch
                    {
                        "Wave" => nx + (NextRand() - 0.5) * 0.12,
                        "Spiral" => (1.0 - dist) + ang * 0.28,
                        "Explosion" => dist + NextRand() * 0.08,
                        _ => NextRand() // Collage
                    };
                    list.Add(new Stamp(nx, ny, sizeFrac, angleDeg, variant, order, NextRand(), (int)(NextRand() * 1000), Hero: false));
                }
            }

            list.Sort((a, b) => a.Order.CompareTo(b.Order));

            // Hero central emblem seals the screen cleanly right at peak fill!
            var hero = new Stamp(0.5, 0.5, 0.62, -3.5, Variant: 1, Order: 1.0, ExitOrder: 0.0, JitterSeed: 99, Hero: true);
            if (pattern == "Explosion") list.Insert(0, hero);
            else list.Add(hero);
            return list;
        }
    }
}
