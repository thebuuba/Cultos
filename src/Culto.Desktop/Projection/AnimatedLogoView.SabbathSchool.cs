using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Culto.Desktop.Projection;

public sealed partial class AnimatedLogoView
{
    private const double SsSvgW = 269.2914;
    private const double SsSvgH = 240.6296;
    private const double SsSvgCx = SsSvgW * 0.5;
    private const double SsSvgCy = SsSvgH * 0.5;

    // Exact frozen vector paths extracted from escuela-sabatica-iglesia-adventista-7-dia-seeklogo.eps
    private static readonly Geometry SsGeoBible = ParseFrozen(
        "F0 M151.019,207.369 C151.019,207.369 116.841,206.415 49.9159,224.537 L16.3737,52.3752 C16.3737,52.3752 64.6999,31.7094 120.339,49.5138 L121.451,55.239 C121.451,55.239 148.277,49.8714 170.453,70.3783 C170.453,70.3783 185.595,65.2516 195.491,64.8939 C195.491,64.8939 202.644,64.417 202.763,70.3783 C202.763,70.3783 202.883,73.8358 199.306,77.8895 C199.306,77.8895 197.875,75.1473 178.203,78.7241 C178.203,78.7241 184.164,85.2815 186.668,91.8389 C186.668,91.8389 205.029,87.4276 196.444,103.642 C196.444,103.642 194.815,102.847 191.159,103.245 C191.159,103.245 201.253,131.859 185.356,159.201 C185.356,159.201 172.06,182.846 147.153,187.477 L151.019,207.369 Z " +
        "M231.457,0 C164.055,1.98236 119.226,42.28 119.226,42.28 C51.9825,20.8996 0,45.6985 0,45.6985 L37.6754,240.63 C90.7705,210.23 133.97,210.945 133.97,210.945 C140.051,219.887 148.873,218.457 148.873,218.457 C167.353,217.741 169.38,203.792 169.38,203.792 C217.547,185.789 269.291,195.128 269.291,195.128 L231.457,0 Z");

    private static readonly Geometry[] SsGeoGlobeBands =
    [
        ParseFrozen("F1 M51.9824,121.049 C51.9824,121.049 89.9757,89.2557 158.173,73.8358 C158.173,73.8358 141.322,60.1646 115.57,68.2719 C115.57,68.2719 96.1755,75.2665 87.9091,92.594 C87.9091,92.594 74.7148,96.4092 51.9824,121.049 Z"),
        ParseFrozen("F1 M64.6999,140.284 C64.6999,140.284 93.9499,112.942 178.203,93.376 C178.203,93.376 174.149,86.1161 168.307,80.9894 C168.307,80.9894 109.211,94.0247 80.7556,109.922 C80.7556,109.922 79.4839,116.439 79.5633,125.421 C79.5633,125.421 68.7535,133.369 64.6999,140.284 Z"),
        ParseFrozen("F1 M85.5246,149.346 C85.5246,149.346 81.8684,142.192 81.4709,136.867 C81.4709,136.867 132.897,110.398 183.608,104.517 C183.608,104.517 188.059,117.075 187.105,128.998 C187.105,128.998 188.218,161.745 156.106,177.801 C156.106,177.801 132.102,189.882 108.098,175.098 C108.098,175.098 149.589,153.956 169.619,160.473 C169.619,160.473 172.122,157.055 172.242,153.002 C172.242,153.002 172.242,147.279 162.227,147.398 C162.227,147.398 125.624,150.736 93.7909,175.893 L100.348,169.216 C100.348,169.216 93.7909,163.374 89.8565,157.294 C89.8565,157.294 156.901,125.5 178.203,132.654 L179.475,128.998 C179.475,128.998 183.091,119.738 171.169,119.738 C171.169,119.738 113.344,128.68 77.3378,158.486 C77.3378,158.486 80.9543,153.677 85.5246,149.346 Z")
    ];

    private static readonly Typeface SsEyebrowTypeface = new(
        new FontFamily("Advent Sans, Advent Sans Logo, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly Typeface SsHeadlineTypeface = new(
        new FontFamily("Advent Sans, Advent Sans Logo, Segoe UI"),
        FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly Typeface SsClockTypeface = new(
        new FontFamily("Advent Sans, Advent Sans Logo, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // Frozen editorial brushes & subtle 35mm grain tiles (no left vertical stripe, no AI clichés)
    private static readonly LinearGradientBrush SsLightBgBrush = BuildSsLinearBrush(
        Color.FromRgb(0xF8, 0xF5, 0xEE), Color.FromRgb(0xEC, 0xE6, 0xD8));
    private static readonly LinearGradientBrush SsDarkBgBrush = BuildSsLinearBrush(
        Color.FromRgb(0x0E, 0x1D, 0x3B), Color.FromRgb(0x07, 0x10, 0x22));

    private static readonly SolidColorBrush SsNavyOfficialBrush = FreezeBrush(Color.FromRgb(0x00, 0x1C, 0x69));
    private static readonly SolidColorBrush SsLightInkBrush = FreezeBrush(Color.FromRgb(0x0C, 0x1B, 0x3D));
    private static readonly SolidColorBrush SsLightMutedBrush = FreezeBrush(Color.FromArgb(158, 0x0C, 0x1B, 0x3D));
    private static readonly Pen SsLightRulePen = FreezePen(Color.FromArgb(52, 0x00, 0x1C, 0x69), 2.0);

    private static readonly SolidColorBrush SsWhiteBrush = FreezeBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush SsDarkInkBrush = FreezeBrush(Color.FromRgb(0xF7, 0xF8, 0xFB));
    private static readonly SolidColorBrush SsDarkMutedBrush = FreezeBrush(Color.FromArgb(158, 0xEB, 0xF0, 0xFA));
    private static readonly SolidColorBrush SsGoldMatteBrush = FreezeBrush(Color.FromRgb(0xD4, 0xA6, 0x4A));
    private static readonly SolidColorBrush SsGoldGlobeBrush = FreezeBrush(Color.FromRgb(0xE5, 0xC2, 0x73));
    private static readonly Pen SsDarkRulePen = FreezePen(Color.FromArgb(48, 0xFF, 0xFF, 0xFF), 2.0);

    private static readonly Lazy<ImageBrush> SsLightGrainBrush = new(() => BuildSsFilmGrainBrush(isDark: false));
    private static readonly Lazy<ImageBrush> SsDarkGrainBrush = new(() => BuildSsFilmGrainBrush(isDark: true));

    private sealed class SsDigitSlot
    {
        public char Prev;
        public char Curr;
        public double ChangeTimeSeconds;
    }

    private readonly Dictionary<string, SsDigitSlot> _ssDigitSlots = new(StringComparer.Ordinal);

    private static LinearGradientBrush BuildSsLinearBrush(Color start, Color end)
    {
        var b = new LinearGradientBrush(start, end, new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    private static ImageBrush BuildSsFilmGrainBrush(bool isDark)
    {
        const int size = 256;
        var pixels = new byte[size * size * 4];
        uint seed = isDark ? 1337u : 4242u;
        for (int i = 0; i < size * size; i++)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            byte v = (byte)(seed >> 24);
            byte lum = isDark ? (v > 128 ? (byte)255 : (byte)0) : (v > 128 ? (byte)160 : (byte)80);
            byte alpha = isDark ? (byte)9 : (byte)10;
            int idx = i * 4;
            pixels[idx + 0] = (byte)((lum * alpha) / 255);
            pixels[idx + 1] = (byte)((lum * alpha) / 255);
            pixels[idx + 2] = (byte)((lum * alpha) / 255);
            pixels[idx + 3] = alpha;
        }

        var wb = new WriteableBitmap(size, size, 96, 96, PixelFormats.Pbgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
        wb.Freeze();

        var brush = new ImageBrush(wb)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, size, size),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }

    private static double EaseOutQuint(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return 1.0 - Math.Pow(1.0 - t, 5.0);
    }

    private static double EaseInOutExpo(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        if (t <= 0.0) return 0.0;
        if (t >= 1.0) return 1.0;
        return t < 0.5
            ? Math.Pow(2.0, 20.0 * t - 10.0) * 0.5
            : (2.0 - Math.Pow(2.0, -20.0 * t + 10.0)) * 0.5;
    }

    private static double SsNorm(double t, double t0, double t1) =>
        t1 <= t0 ? (t >= t1 ? 1.0 : 0.0) : Math.Clamp((t - t0) / (t1 - t0), 0.0, 1.0);

    // ==================== ENTRANCE & LIVE HOLD (BROADCAST EDITORIAL) ====================
    private void RenderSabbathSchoolEditorial(DrawingContext dc, double w, double h)
    {
        double p = Math.Clamp(_entranceProgress, 0.0, 1.0);
        double liveT = _liveTimeSeconds;
        bool isLight = !string.Equals(_options.SabbathSchoolTheme, "DeepNavy", StringComparison.OrdinalIgnoreCase);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double logoTargetY = h * 0.285;
        double logoTargetW = w * (285.0 / 1920.0);
        double eyebrowY = h * 0.495;
        double headlineY = h * 0.585;
        double ruleY = h * 0.678;
        double clockY = h * 0.775;

        double wipeP = p >= 0.999 ? 1.0 : EaseInOutExpo(SsNorm(p, 0.20, 0.57));

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            if (wipeP > 0.002)
                DrawSsEditorialBackdrop(dc, w, h, isLight, wipeP, liveT);

            // 1. Logo enters cleanly sin fondo over outgoing scene, then lifts to its editorial anchor
            double bibleU = p >= 0.999 ? 1.0 : EaseOutQuint(SsNorm(p, 0.00, 0.28));
            double bibleAlpha = p >= 0.999 ? 1.0 : SmoothStepRange(0.00, 0.10, p);

            double[] gOffsets = new double[3];
            double[] gAlphas = new double[3];
            double baseOffsetPx = w * (85.0 / 1920.0);
            for (int i = 0; i < 3; i++)
            {
                double start = 0.09 + i * 0.05;
                double end = 0.35 + i * 0.05;
                gOffsets[i] = p >= 0.999 ? 0.0 : Lerp(-baseOffsetPx, 0.0, EaseOutQuint(SsNorm(p, start, end)));
                gAlphas[i] = p >= 0.999 ? 1.0 : SmoothStepRange(start, start + 0.10, p);
            }

            double liftU = p >= 0.999 ? 1.0 : EaseInOutCubic(SsNorm(p, 0.26, 0.61));
            double logoY = Lerp(h * 0.44, logoTargetY, liftU);
            double curLogoW = Lerp(w * (330.0 / 1920.0), logoTargetW, liftU);

            // Preserve crisp contrast while the cream wipe passes behind the logo
            double wipeTopY = h * (1.0 - wipeP);
            bool logoOverNewBg = wipeTopY < logoY + h * 0.02;
            Brush bibleBrush = isLight
                ? (logoOverNewBg ? SsNavyOfficialBrush : SsWhiteBrush)
                : SsWhiteBrush;
            Brush globeBrush = isLight
                ? (logoOverNewBg ? SsNavyOfficialBrush : SsGoldGlobeBrush)
                : SsGoldGlobeBrush;

            DrawSsLogo(dc, w * 0.5, logoY, curLogoW, bibleBrush, globeBrush, bibleU, gOffsets, gAlphas, bibleAlpha);

            // 2. Track-matte masked editorial typography (zero boxes, zero pills, zero diamonds)
            double eyebrowRev = p >= 0.999 ? 1.0 : SsNorm(p, 0.47, 0.76);
            double headlineRev = p >= 0.999 ? 1.0 : SsNorm(p, 0.53, 0.83);
            double ruleRev = p >= 0.999 ? 1.0 : SsNorm(p, 0.60, 0.87);
            DrawSsEditorialTypography(dc, w, h, dpi, isLight, eyebrowY, headlineY, ruleY, eyebrowRev, headlineRev, ruleRev, exiting: false);

            // 3. Real-time rolling clock underneath (pure broadcast typography)
            double clockRev = p >= 0.999 ? 1.0 : SsNorm(p, 0.67, 0.98);
            DrawSsRollingClock(dc, w, h, dpi, isLight, w * 0.5, clockY, clockRev, 1.0);
        }
        finally
        {
            dc.Pop();
        }
    }

    // ==================== DEDICATED EXIT (BROADCAST EDITORIAL) ====================
    private void RenderSabbathSchoolEditorialExit(DrawingContext dc, double w, double h)
    {
        double x = Math.Clamp(_exitProgress, 0.0, 1.0);
        if (x >= 0.999) return;

        double liveT = _liveTimeSeconds;
        bool isLight = !string.Equals(_options.SabbathSchoolTheme, "DeepNavy", StringComparison.OrdinalIgnoreCase);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double logoTargetY = h * 0.285;
        double logoTargetW = w * (285.0 / 1920.0);
        double eyebrowY = h * 0.495;
        double headlineY = h * 0.585;
        double ruleY = h * 0.678;
        double clockY = h * 0.775;

        double wipeDown = 1.0 - EaseInOutExpo(SsNorm(x, 0.21, 0.80));

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            if (wipeDown > 0.002)
                DrawSsEditorialBackdrop(dc, w, h, isLight, wipeDown, liveT);

            // 1. Text & clock retract cleanly into their track-matte clips first
            double textOut = 1.0 - EaseInQuart(SsNorm(x, 0.00, 0.33));
            double ruleOut = 1.0 - EaseInQuart(SsNorm(x, 0.02, 0.29));
            DrawSsEditorialTypography(dc, w, h, dpi, isLight, eyebrowY, headlineY, ruleY, textOut, textOut, ruleOut, exiting: true);

            double clockRev = 1.0 - EaseInQuart(SsNorm(x, 0.00, 0.27));
            double clockAlpha = 1.0 - SmoothStepRange(0.10, 0.29, x);
            DrawSsRollingClock(dc, w, h, dpi, isLight, w * 0.5, clockY, clockRev, clockAlpha);

            // 2. Logo lingers cleanly sin fondo over the incoming scene, then glides away in reverse
            double wipeTopY = h * (1.0 - wipeDown);
            bool logoOverBg = wipeTopY < logoTargetY + h * 0.02;
            Brush bibleBrush = isLight
                ? (logoOverBg ? SsNavyOfficialBrush : SsWhiteBrush)
                : SsWhiteBrush;
            Brush globeBrush = isLight
                ? (logoOverBg ? SsNavyOfficialBrush : SsGoldGlobeBrush)
                : SsGoldGlobeBrush;

            double logoOut = EaseInQuart(SsNorm(x, 0.50, 0.98));
            double baseOffsetPx = w * (75.0 / 1920.0);
            double[] gOffsets = new double[3];
            double[] gAlphas = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double start = 0.44 + (2 - i) * 0.06;
                gOffsets[i] = Lerp(0.0, baseOffsetPx, EaseInQuart(SsNorm(x, start, start + 0.42)));
                gAlphas[i] = 1.0 - SmoothStepRange(0.58, 0.94, x);
            }

            DrawSsLogo(
                dc,
                w * 0.5,
                logoTargetY - logoOut * (h * 0.032),
                logoTargetW * Lerp(1.0, 0.92, logoOut),
                bibleBrush,
                globeBrush,
                1.0,
                gOffsets,
                gAlphas,
                1.0 - SmoothStepRange(0.66, 0.99, x));
        }
        finally
        {
            dc.Pop();
        }
    }

    private static void DrawSsEditorialBackdrop(DrawingContext dc, double w, double h, bool isLight, double wipeProgress, double liveT)
    {
        double wipeH = h * Math.Clamp(wipeProgress, 0.0, 1.0);
        double topY = h - wipeH;

        dc.PushClip(new RectangleGeometry(new Rect(0, topY, w, wipeH)));
        try
        {
            // Clean full-bleed matte editorial canvas (zero left vertical stripe!)
            dc.DrawRectangle(isLight ? SsLightBgBrush : SsDarkBgBrush, null, new Rect(0, 0, w, h));

            // Barely perceptible drifting studio daylight / ambient wash
            double driftNorm = Math.Sin(liveT * 0.22) * 0.045;
            if (isLight)
            {
                var wash = new RadialGradientBrush
                {
                    Center = new Point(0.82 + driftNorm, 0.12),
                    GradientOrigin = new Point(0.82 + driftNorm, 0.12),
                    RadiusX = 0.52,
                    RadiusY = 0.82
                };
                wash.GradientStops.Add(new GradientStop(Color.FromArgb(140, 255, 255, 255), 0.0));
                wash.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
                wash.Freeze();
                dc.DrawRectangle(wash, null, new Rect(0, 0, w, h));
                dc.DrawRectangle(SsLightGrainBrush.Value, null, new Rect(0, 0, w, h));
            }
            else
            {
                var wash = new RadialGradientBrush
                {
                    Center = new Point(0.24 + driftNorm, 0.18),
                    GradientOrigin = new Point(0.24 + driftNorm, 0.18),
                    RadiusX = 0.54,
                    RadiusY = 0.85
                };
                wash.GradientStops.Add(new GradientStop(Color.FromArgb(56, 44, 88, 170), 0.0));
                wash.GradientStops.Add(new GradientStop(Color.FromArgb(0, 14, 29, 59), 1.0));
                wash.Freeze();
                dc.DrawRectangle(wash, null, new Rect(0, 0, w, h));
                dc.DrawRectangle(SsDarkGrainBrush.Value, null, new Rect(0, 0, w, h));
            }

            // Crisp thin leading edge line ONLY while wipe is actively sweeping
            if (wipeProgress > 0.01 && wipeProgress < 0.995)
            {
                double edgeH = Math.Max(2.0, h * (5.0 / 1080.0));
                dc.DrawRectangle(isLight ? SsNavyOfficialBrush : SsGoldMatteBrush, null, new Rect(0, topY, w, edgeH));
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private static void DrawSsLogo(DrawingContext dc, double cx, double cy, double targetWidth,
        Brush bibleBrush, Brush globeBrush, double bibleProgress, double[] globeOffsets, double[] globeAlphas, double alpha)
    {
        if (alpha <= 0.002) return;
        double scale = targetWidth / SsSvgW;

        dc.PushOpacity(Math.Clamp(alpha, 0.0, 1.0));
        dc.PushTransform(new TranslateTransform(cx, cy));
        try
        {
            // 1. Open Bible vector
            if (bibleProgress > 0.002)
            {
                double bSx = Lerp(0.86, 1.0, bibleProgress);
                double bSy = Lerp(0.94, 1.0, bibleProgress);
                var tg = new TransformGroup();
                tg.Children.Add(new TranslateTransform(-SsSvgCx, -SsSvgCy));
                tg.Children.Add(new ScaleTransform(scale * bSx, scale * bSy));
                dc.PushTransform(tg);
                dc.DrawGeometry(bibleBrush, null, SsGeoBible);
                dc.Pop();
            }

            // 2. Three globe curved bands
            for (int i = 0; i < SsGeoGlobeBands.Length; i++)
            {
                double ga = globeAlphas[i];
                if (ga <= 0.002) continue;
                double ox = globeOffsets[i];
                dc.PushOpacity(Math.Clamp(ga, 0.0, 1.0));
                var tg = new TransformGroup();
                tg.Children.Add(new TranslateTransform(-SsSvgCx, -SsSvgCy));
                tg.Children.Add(new ScaleTransform(scale, scale));
                tg.Children.Add(new TranslateTransform(ox, -ox * 0.24));
                dc.PushTransform(tg);
                dc.DrawGeometry(globeBrush, null, SsGeoGlobeBands[i]);
                dc.Pop();
                dc.Pop();
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private void DrawSsEditorialTypography(DrawingContext dc, double w, double h, double dpi, bool isLight,
        double eyebrowY, double headlineY, double ruleY, double eyebrowRev, double headlineRev, double ruleRev, bool exiting)
    {
        double scale = h / 1080.0;
        Brush inkBrush = isLight ? SsLightInkBrush : SsDarkInkBrush;
        Brush accentBrush = isLight ? SsNavyOfficialBrush : SsGoldMatteBrush;
        Pen rulePen = isLight ? SsLightRulePen : SsDarkRulePen;

        // 1. Tracked uppercase eyebrow: "PROGRAMA DE ESCUELA SABÁTICA"
        string eyebrowText = (_options.SabbathSchoolTitle ?? "").Trim();
        if (eyebrowRev > 0.003 && eyebrowText.Length > 0)
        {
            string upper = eyebrowText.ToUpper(CultureInfo.GetCultureInfo("es-ES"));
            double fontSize = Math.Max(10.0, 28.0 * scale);
            double tracking = 8.5 * scale;
            double clipH = fontSize * 2.4;
            double u = exiting ? eyebrowRev : EaseOutQuint(eyebrowRev);
            double dy = Lerp(exiting ? -fontSize * 1.25 : fontSize * 1.45, 0.0, u);

            dc.PushClip(new RectangleGeometry(new Rect(0, eyebrowY - clipH * 0.5, w, clipH)));
            dc.PushOpacity(Math.Clamp(SmoothStepRange(0.0, 1.0, eyebrowRev), 0.0, 1.0));
            try
            {
                DrawSsSpacedCenteredText(dc, upper, SsEyebrowTypeface, fontSize, accentBrush, w * 0.5, eyebrowY + dy, tracking, dpi);
            }
            finally
            {
                dc.Pop();
                dc.Pop();
            }
        }

        // 2. Bold clean headline: "División de Clases"
        string headlineText = (_options.SabbathSchoolSubtitle ?? "").Trim();
        if (headlineRev > 0.003 && headlineText.Length > 0)
        {
            double fontSize = Math.Max(16.0, 84.0 * scale);
            double clipH = fontSize * 1.65;
            double u = exiting ? headlineRev : EaseOutQuint(headlineRev);
            double dy = Lerp(exiting ? -fontSize * 0.72 : fontSize * 0.92, 0.0, u);

            var ft = new FormattedText(headlineText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                SsHeadlineTypeface, fontSize, inkBrush, dpi);
            // Fit safely if operator enters a longer custom subtitle
            double maxTextW = w * 0.86;
            if (ft.Width > maxTextW && ft.Width > 1.0)
            {
                ft = new FormattedText(headlineText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    SsHeadlineTypeface, fontSize * (maxTextW / ft.Width), inkBrush, dpi);
            }

            dc.PushClip(new RectangleGeometry(new Rect(0, headlineY - clipH * 0.5, w, clipH)));
            dc.PushOpacity(Math.Clamp(SmoothStepRange(0.0, 1.0, headlineRev), 0.0, 1.0));
            try
            {
                dc.DrawText(ft, new Point((w - ft.Width) * 0.5, headlineY - ft.Height * 0.5 + dy));
            }
            finally
            {
                dc.Pop();
                dc.Pop();
            }
        }

        // 3. Simple solid hairline divider (zero diamonds, zero glow)
        if (ruleRev > 0.003)
        {
            double halfW = w * (140.0 / 1920.0) * (exiting ? ruleRev : EaseOutQuint(ruleRev));
            dc.PushOpacity(Math.Clamp(ruleRev, 0.0, 1.0));
            dc.DrawLine(rulePen, new Point(w * 0.5 - halfW, ruleY), new Point(w * 0.5 + halfW, ruleY));
            dc.Pop();
        }
    }

    private void DrawSsRollingClock(DrawingContext dc, double w, double h, double dpi, bool isLight,
        double centerX, double centerY, double reveal, double alpha)
    {
        if (reveal <= 0.003 || alpha <= 0.003) return;

        DateTime now = _manualCaptureMode
            ? new DateTime(2026, 12, 5, 10, 15, 32, 0)
            : DateTime.Now;

        bool use24 = _options.SabbathSchoolUse24Hour;
        bool showSec = _options.SabbathSchoolShowSeconds;
        int rawH = now.Hour;
        string hoursStr = use24
            ? rawH.ToString("00", CultureInfo.InvariantCulture)
            : (rawH % 12 == 0 ? 12 : rawH % 12).ToString(CultureInfo.InvariantCulture);
        string minStr = now.Minute.ToString("00", CultureInfo.InvariantCulture);
        string secStr = now.Second.ToString("00", CultureInfo.InvariantCulture);
        string ampm = use24 ? "" : (rawH >= 12 ? "PM" : "AM");
        string timeStr = showSec ? $"{hoursStr}:{minStr}:{secStr}" : $"{hoursStr}:{minStr}";

        double nowSec = _liveTimeSeconds;
        for (int i = 0; i < timeStr.Length; i++)
        {
            char ch = timeStr[i];
            string key = $"{timeStr.Length}_{i}";
            if (!_ssDigitSlots.TryGetValue(key, out var slot))
            {
                _ssDigitSlots[key] = new SsDigitSlot { Prev = ch, Curr = ch, ChangeTimeSeconds = -10.0 };
            }
            else if (slot.Curr != ch)
            {
                slot.Prev = slot.Curr;
                slot.Curr = ch;
                slot.ChangeTimeSeconds = nowSec;
            }
        }

        double scale = h / 1080.0;
        double fontSize = Math.Max(14.0, 72.0 * scale);
        double ampmSize = Math.Max(9.0, fontSize * 0.34);

        Brush inkBrush = isLight ? SsLightInkBrush : SsDarkInkBrush;
        Brush mutedBrush = isLight ? SsLightMutedBrush : SsDarkMutedBrush;
        Brush accentBrush = isLight ? SsNavyOfficialBrush : SsGoldMatteBrush;

        double colonAlpha = 0.55 + 0.45 * (0.5 + 0.5 * Math.Cos((now.Millisecond / 1000.0) * Math.PI * 2.0));
        double revEase = EaseOutQuint(reveal);
        double revealDy = Lerp(fontSize * 0.85, 0.0, revEase);

        var zeroFt = new FormattedText("0", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            SsClockTypeface, fontSize, inkBrush, dpi);
        var colonFt = new FormattedText(":", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            SsClockTypeface, fontSize, accentBrush, dpi);
        FormattedText? ampmFt = ampm.Length > 0
            ? new FormattedText(ampm, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SsEyebrowTypeface, ampmSize, mutedBrush, dpi)
            : null;

        double digitW = zeroFt.Width * 1.04;
        double colonW = colonFt.Width * 1.15;
        double totalW = 0.0;
        for (int i = 0; i < timeStr.Length; i++)
            totalW += timeStr[i] == ':' ? colonW : digitW;
        double ampmGap = fontSize * 0.18;
        if (ampmFt is not null)
            totalW += ampmGap + ampmFt.Width;

        double startX = centerX - totalW * 0.5;
        double slotH = fontSize * 1.24;

        dc.PushOpacity(Math.Clamp(alpha * SmoothStepRange(0.0, 1.0, reveal), 0.0, 1.0));
        dc.PushClip(new RectangleGeometry(new Rect(startX - 24.0 * scale, centerY - slotH * 0.52, totalW + 48.0 * scale, slotH * 1.04)));
        try
        {
            double curX = startX;
            for (int i = 0; i < timeStr.Length; i++)
            {
                char ch = timeStr[i];
                if (ch == ':')
                {
                    dc.PushOpacity(colonAlpha);
                    dc.DrawText(colonFt, new Point(curX + (colonW - colonFt.Width) * 0.5, centerY - colonFt.Height * 0.5 - fontSize * 0.05 + revealDy));
                    dc.Pop();
                    curX += colonW;
                    continue;
                }

                bool isSecondsDigit = showSec && i >= timeStr.Length - 2;
                Brush digitBrush = isSecondsDigit ? mutedBrush : inkBrush;
                string key = $"{timeStr.Length}_{i}";
                var slot = _ssDigitSlots[key];
                double dt = _manualCaptureMode ? 1.0 : Math.Clamp((nowSec - slot.ChangeTimeSeconds) / 0.28, 0.0, 1.0);
                double roll = EaseOutQuart(dt);

                if (dt < 0.999)
                {
                    var prevFt = new FormattedText(slot.Prev.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        SsClockTypeface, fontSize, digitBrush, dpi);
                    dc.PushOpacity(1.0 - roll);
                    dc.DrawText(prevFt, new Point(curX + (digitW - prevFt.Width) * 0.5,
                        centerY - prevFt.Height * 0.5 + revealDy - roll * fontSize * 0.72));
                    dc.Pop();

                    var currFt = new FormattedText(slot.Curr.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        SsClockTypeface, fontSize, digitBrush, dpi);
                    dc.PushOpacity(roll);
                    dc.DrawText(currFt, new Point(curX + (digitW - currFt.Width) * 0.5,
                        centerY - currFt.Height * 0.5 + revealDy + (1.0 - roll) * fontSize * 0.72));
                    dc.Pop();
                }
                else
                {
                    var currFt = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        SsClockTypeface, fontSize, digitBrush, dpi);
                    dc.DrawText(currFt, new Point(curX + (digitW - currFt.Width) * 0.5,
                        centerY - currFt.Height * 0.5 + revealDy));
                }

                curX += digitW;
            }

            if (ampmFt is not null)
            {
                dc.DrawText(ampmFt, new Point(curX + ampmGap, centerY - ampmFt.Height * 0.5 + fontSize * 0.11 + revealDy));
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private readonly record struct SsSpacedTextKey(string Text, Typeface Typeface, double FontSize, Brush Brush, double Dpi);
    private sealed record SsSpacedTextEntry(FormattedText[] Glyphs, double TotalWidth, double MaxHeight);
    private static readonly Dictionary<SsSpacedTextKey, SsSpacedTextEntry> SsSpacedTextCache = new();

    private static void DrawSsSpacedCenteredText(DrawingContext dc, string text, Typeface typeface,
        double fontSize, Brush brush, double centerX, double centerY, double tracking, double dpi)
    {
        var key = new SsSpacedTextKey(text, typeface, Math.Round(fontSize, 2), brush, Math.Round(dpi, 3));
        if (!SsSpacedTextCache.TryGetValue(key, out var entry))
        {
            if (SsSpacedTextCache.Count > 48) SsSpacedTextCache.Clear();
            var glyphs = new FormattedText[text.Length];
            double rawW = 0.0;
            double maxH = 0.0;
            for (int i = 0; i < text.Length; i++)
            {
                var ft = new FormattedText(text[i].ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    typeface, fontSize, brush, dpi);
                glyphs[i] = ft;
                rawW += ft.Width;
                if (ft.Height > maxH) maxH = ft.Height;
            }
            entry = new SsSpacedTextEntry(glyphs, rawW, maxH);
            SsSpacedTextCache[key] = entry;
        }

        double totalW = entry.TotalWidth;
        if (text.Length > 1)
            totalW += tracking * (text.Length - 1);

        double x = centerX - totalW * 0.5;
        double y = centerY - entry.MaxHeight * 0.5;
        for (int i = 0; i < entry.Glyphs.Length; i++)
        {
            dc.DrawText(entry.Glyphs[i], new Point(x, y));
            x += entry.Glyphs[i].Width + tracking;
        }
    }
}
