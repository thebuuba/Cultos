using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Culto.Desktop.Projection;

public sealed partial class AnimatedLogoView
{
    private const double JaSvgW = 1963.01;
    private const double JaSvgH = 1299.22;
    private const double JaSvgCx = 981.505;
    private const double JaSvgCy = 649.61;

    private static readonly Typeface JaTitleTypeface = new(
        new FontFamily("Advent Sans, Advent Sans Logo, Segoe UI"),
        FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);

    private static readonly Typeface JaLocalTypeface = new(
        new FontFamily("Advent Sans, Advent Sans Logo, Segoe UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    // Exact frozen vector paths from Logo Ja.svg (FillRule.EvenOdd via F0 prefix).
    private static readonly Geometry JaGeoYellowHalf = ParseFrozen("F0 M989.97,27.85v1256.34c359.37,0,964.66-189.02,964.66-650.61S1182.45-29.66,989.97,27.85h0Z");
    private static readonly Geometry JaGeoBlueHalf = ParseFrozen("F0 M989.97,1285.63V10.03C526.72,10.03,21.07,257.97,21.07,646.41s442.04,639.23,968.89,639.23h0Z");
    private static readonly Geometry JaGeoAngelTop = ParseFrozen("F0 M1593.46,472.65c-22.59-58.03,124.03-25.64,164.95-58.64h-281.62v36.77c-5-8.04-13.86-13.55-23.85-13.55-15.26,0-28.11,12.82-28.11,28.09,0,2.94,0.62,5.73,1.5,8.41l-184.75-12.08-28.72-26.89v86.16l28.72-29.95,112.17-10.26,40.54,43.26h414.82l48.89-51.33h-264.54ZM1433.4,499.52l-49.13-21.6,42.15-3.86c3.77,11.1,14.31,19.37,26.51,19.37,9.99,0,18.85-5.53,23.85-13.57v2.57c-12.22,15.27-26.27,20.77-43.38,17.09h0Z");
    private static readonly Geometry JaGeoAngelMid = ParseFrozen("F0 M1513.31,650.87c-22.6-57.43,124.62-25.65,164.95-58.02h-281v37.15c-4.75-8.32-13.53-13.95-23.85-13.95-15.88,0-28.09,12.22-28.09,27.5,0,2.96,0.56,5.76,1.42,8.44l-185.32-12.12-28.71-26.27v85.53l28.71-29.92,112.75-10.34,40.59,43.31h414.21l48.86-51.32h-264.52ZM1353.23,677.76l-48.7-21.66,42.27-3.86c3.62,11.14,13.88,19.39,26.59,19.39,10.32,0,19.1-5.89,23.85-14.41v3.42c-12.84,15.28-26.9,20.77-44.02,17.12h0Z");
    private static readonly Geometry JaGeoAngelBot = ParseFrozen("F0 M1440.43,832.69c-22.62-58.03,124.61-25.67,164.94-58.65h-281.64v36.51c-4.9-7.91-13.57-13.28-23.83-13.28-15.26,0-27.48,12.81-27.48,28.1,0,2.93,0.58,5.75,1.42,8.45l-185.31-12.14-28.72-26.88v86.14l28.72-29.95,112.24-10.25,41.08,43.25,414.2-0.6,48.88-50.7h-264.52ZM1280.36,859.56l-48.71-21.65,42.27-3.87c3.61,11.13,13.75,19.42,25.98,19.42,10.26,0,18.94-5.4,23.83-13.31v1.69c-12.21,15.91-26.26,21.39-43.37,17.72h0Z");
    private static readonly Geometry JaGeoCrossV = ParseFrozen("F0 M1017.19,8.55 L1017.19,1291.08 L950.2,1291.08 L950.2,8.55 Z");
    private static readonly Geometry JaGeoCrossH = ParseFrozen("F0 M1235.57,310.73 L724.82,310.73 L724.82,243.06 L1235.57,243.06 Z");
    private static readonly Geometry[] JaGeoLats =
    [
        ParseFrozen("F0 M436.85,117.91 L975.31,117.91 L975.31,135.34 L436.85,135.34 Z"),
        ParseFrozen("F0 M96.16,378.73 L975.31,378.73 L975.31,395.49 L96.16,395.49 Z"),
        ParseFrozen("F0 M15.22,638.67 L975.31,638.67 L975.31,655.42 L15.22,655.42 Z"),
        ParseFrozen("F0 M96.16,895.58 L975.31,895.58 L975.31,913.02 L96.16,913.02 Z"),
        ParseFrozen("F0 M402.08,1154.35 L975.31,1154.35 L975.31,1171.08 L402.08,1171.08 Z")
    ];
    private static readonly Geometry[] JaGeoLons =
    [
        ParseFrozen("F0 M963.44,9.3c-152.1,152.82-239.32,397.03-241.41,642.63h-16.74c1.35-243.05,85.94-485.43,233.84-641.66,4.1-4.35,6.49-1.67,10.69-5.87l13.63,4.9h0ZM722.03,651.93c-1.4,227.46,70.47,456.34,232.34,614.72l-11.86,12.56c-165.36-161.87-238.62-395.63-237.23-627.28h16.74Z"),
        ParseFrozen("F0 M908.33,19.77c-192.58,110.95-320.96,246.31-390.04,387.94l-14.66-7.66C573.41,255.62,703.89,118.15,899.95,5.12l8.38,14.65h0ZM518.29,407.71c-43.26,89.33-62.79,181.41-59.31,270.75l-16.74,0.67c-3.49-92.1,16.74-186.99,61.4-279.09l14.66,7.66h0ZM458.98,678.47c3.49,90.7,29.31,179.31,77.46,262.33l-14.65,8.38c-49.55-85.11-76.06-176.53-79.54-270.04l16.74,-0.67h0ZM536.44,940.8c73.26,127,198.85,240.72,371.2,324.46l14.18,6.25-21.15,9.08c-175.84-85.1-303.53-200.95-378.88-331.41l14.65-8.38h0Z"),
        ParseFrozen("F0 M836.46,28.85c-254.68,105.36-431.2,230.26-533.77,362.13l-13.95-10.47C393.39,246.54,572.72,119.55,830.18,13.49l6.28,15.36h0ZM302.69,390.98c-74.66,95.59-110.25,194.65-107.45,290.24l-16.76,0.7c-2.79-99.77,33.5-202.33,110.25-301.41l13.95,10.47h0ZM195.24,681.22c2.78,96.99,43.25,191.89,120.7,279.8l-12.57,11.17c-80.23-90.72-122.1-189.8-124.89-290.27l16.76,-0.7h0ZM315.94,961.03c104.66,118.61,276.31,223.98,511.45,303.54l-5.59,16.02c-237.93-80.23-411.67-187.68-518.43-308.39l12.57-11.17h0Z")
    ];
    private static readonly Geometry JaGeoLetters = ParseFrozen("F0 M577.55,790.82v-79.84h20.15l-12.95-134.52c-0.72-8.63-2.16-18.7-2.88-28.76-0.72-10.8-2.15-25.9-3.6-46.78,0,4.33-0.72,8.65-0.72,13.68v-85.6h59l68.34,441.67h-90.65l-8.63-79.85h-28.06ZM304.92,705.94v53.24c0,12.93,2.15,23.03,5.03,29.49,2.88,5.74,7.92,9.35,13.66,9.35,7.21,0,12.95-2.89,15.83-9.35,2.88-5.76,5.03-15.83,5.03-29.49v-330.19h85.62v311.47c0,45.33-8.64,79.88-26.62,102.87-17.99,22.3-44.6,33.82-79.86,33.82s-59.7-11.52-76.97-34.52c-17.26-23.03-25.9-56.85-25.9-102.17v-34.52h84.17ZM577.55,429v85.6c-0.71,7.89-1.44,15.11-2.15,23.01-1.44,12.95-2.88,25.9-4.31,39.57l-14.39,133.79h20.85v79.84h-30.21l-8.62,79.85h-86.33l69.79-441.67h55.38Z");
    private static readonly Geometry JaGeoOuterRing = ParseFrozen("F0 M0,649.6c0,358.2,440.3,649.61,981.5,649.61s981.51-291.41,981.51-649.61S1522.69,0,981.5,0,0,291.4,0,649.6h0ZM29.08,649.6C29.08,307.43,456.33,29.08,981.5,29.08s952.43,278.35,952.43,620.52-427.25,620.53-952.43,620.53S29.08,991.77,29.08,649.6h0Z");
    private static readonly Geometry JaGeoOvalClip = ParseFrozen("F0 M0,649.6c0,358.2,440.3,649.61,981.5,649.61s981.51-291.41,981.51-649.61S1522.69,0,981.5,0,0,291.4,0,649.6Z");

    // Pre-baked handmade organic Papel Maché oval contour (in SVG coordinate space, slightly wider than outer ring).
    private static readonly Geometry JaMacheBorderGeometry = BuildJaMacheOvalGeometry();
    private static readonly Geometry JaStar5Geometry = BuildUnitStarGeometry(5, 0.45);
    private static readonly Geometry JaStar4Geometry = BuildUnitStarGeometry(4, 0.36);

    // Frozen JA brand & clean paper-craft palette brushes / pens.
    private static readonly SolidColorBrush JaYellowBrush = FreezeBrush(Color.FromRgb(0xFF, 0xCD, 0x00));
    private static readonly SolidColorBrush JaBlueBrush = FreezeBrush(Color.FromRgb(0x3C, 0xB4, 0xE5));
    private static readonly SolidColorBrush JaInkBrush = FreezeBrush(Color.FromRgb(0x1D, 0x1D, 0x1B));
    private static readonly SolidColorBrush JaMacheBaseBrush = FreezeBrush(Color.FromRgb(0xFA, 0xF6, 0xEC));
    private static readonly SolidColorBrush JaMacheRimBrush = FreezeBrush(Color.FromRgb(0xDD, 0xD4, 0xC0));
    private static readonly SolidColorBrush JaMacheShadowBrush = FreezeBrush(Color.FromArgb(92, 5, 12, 28));
    private static readonly SolidColorBrush JaHalftoneBrush = FreezeBrush(Color.FromArgb(22, 255, 246, 210));
    private static readonly SolidColorBrush JaStarShadowBrush = FreezeBrush(Color.FromArgb(72, 0, 0, 0));
    private static readonly SolidColorBrush JaTextShadowBrush = FreezeBrush(Color.FromArgb(128, 0, 0, 0));
    private static readonly Pen JaMacheHighlightPen = FreezePen(Color.FromArgb(195, 255, 255, 255), 11.0);
    private static readonly Pen JaStarWhitePen = FreezePen(Color.FromRgb(0xFF, 0xFD, 0xF5), 0.14);

    private static readonly LinearGradientBrush JaMacheVolumeBrush = BuildJaMacheVolumeBrush();
    private static readonly Lazy<ImageBrush> JaMacheTextureBrush = new(BuildJaMacheTextureBrush);

    private readonly struct JaPaperStar(double x, double y, double r, bool fivePoint, Color color, bool outline, double baseRot, double phase)
    {
        public readonly double X = x, Y = y, R = r, BaseRot = baseRot, Phase = phase;
        public readonly bool FivePoint = fivePoint, Outline = outline;
        public readonly SolidColorBrush Fill = FreezeBrush(color);
    }

    // Balanced joyful stars floating around the composition (zero corner squares!).
    private static readonly JaPaperStar[] JaStars =
    [
        new(0.16, 0.25, 28, true,  Color.FromRgb(0xFF, 0xCD, 0x00), true,  -0.20, 0.4),
        new(0.84, 0.24, 26, true,  Color.FromRgb(0x3C, 0xB4, 0xE5), true,   0.25, 1.9),
        new(0.22, 0.68, 22, true,  Color.FromRgb(0x3C, 0xB4, 0xE5), true,   0.15, 3.1),
        new(0.79, 0.67, 25, true,  Color.FromRgb(0xFF, 0xCD, 0x00), true,  -0.22, 4.5),
        new(0.10, 0.48, 15, false, Color.FromRgb(0xFF, 0xFD, 0xF5), false,  0.00, 2.3),
        new(0.90, 0.46, 16, false, Color.FromRgb(0xFF, 0xE3, 0x7A), false,  0.30, 5.2),
        new(0.30, 0.14, 13, false, Color.FromRgb(0x8A, 0xE2, 0xFF), false,  0.10, 1.1),
        new(0.71, 0.13, 14, false, Color.FromRgb(0xFF, 0xFD, 0xF5), false, -0.10, 3.8),
        new(0.32, 0.84, 12, false, Color.FromRgb(0xFF, 0xE3, 0x7A), false,  0.20, 0.9),
        new(0.69, 0.85, 12, false, Color.FromRgb(0x8A, 0xE2, 0xFF), false, -0.20, 2.7)
    ];

    private static Geometry ParseFrozen(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    private static Geometry BuildJaMacheOvalGeometry()
    {
        const int n = 72;
        double rx = JaSvgCx * 1.056;
        double ry = JaSvgCy * 1.082;
        var pts = new Point[n];
        for (int i = 0; i < n; i++)
        {
            double ang = -Math.PI * 0.5 + (i * Math.PI * 2.0) / n;
            double s1 = Math.Sin(i * 19.7 + 1.3) * 43758.5453;
            double r1 = (s1 - Math.Floor(s1)) * 2.0 - 1.0;
            double wave = Math.Sin(i * 0.95) * 0.6 + Math.Cos(i * 2.15) * 0.4;
            double rough = (r1 * 0.62 + wave * 0.45) * 14.0;
            double px = Math.Cos(ang) * rx;
            double py = Math.Sin(ang) * ry;
            double len = Math.Max(1.0, Math.Sqrt(px * px + py * py));
            pts[i] = new Point(JaSvgCx + px + (px / len) * rough, JaSvgCy + py + (py / len) * rough);
        }

        var geo = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = geo.Open())
        {
            var firstMid = new Point((pts[n - 1].X + pts[0].X) * 0.5, (pts[n - 1].Y + pts[0].Y) * 0.5);
            ctx.BeginFigure(firstMid, isFilled: true, isClosed: true);
            for (int i = 0; i < n; i++)
            {
                var curr = pts[i];
                var next = pts[(i + 1) % n];
                var mid = new Point((curr.X + next.X) * 0.5, (curr.Y + next.Y) * 0.5);
                ctx.QuadraticBezierTo(curr, mid, isStroked: true, isSmoothJoin: true);
            }
        }
        geo.Freeze();
        return geo;
    }

    private static Geometry BuildUnitStarGeometry(int points, double innerRatio)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i < points * 2; i++)
            {
                double r = i % 2 == 0 ? 1.0 : innerRatio;
                double a = (i * Math.PI) / points;
                var pt = new Point(Math.Cos(a) * r, Math.Sin(a) * r);
                if (i == 0) ctx.BeginFigure(pt, isFilled: true, isClosed: true);
                else ctx.LineTo(pt, isStroked: true, isSmoothJoin: false);
            }
        }
        geo.Freeze();
        return geo;
    }

    private static LinearGradientBrush BuildJaMacheVolumeBrush()
    {
        var g = new LinearGradientBrush
        {
            StartPoint = new Point(0.08, 0.06),
            EndPoint = new Point(0.92, 0.94)
        };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(128, 255, 255, 255), 0.0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 250, 245, 232), 0.55));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(58, 165, 152, 128), 1.0));
        g.Freeze();
        return g;
    }

    private static ImageBrush BuildJaMacheTextureBrush()
    {
        // Tileable 160x160 procedural craft paper-mâché texture (subtle matte fibers + pasted paper tone).
        const int sz = 160;
        var pixels = new byte[sz * sz * 4];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                double n1 = Hash2(x + 17, y + 31);
                double strip = Math.Sin((x * 0.07 + y * 0.045) * Math.PI) * 0.5 + Math.Cos((x * 0.04 - y * 0.08) * Math.PI) * 0.5;
                double delta = (n1 - 0.5) * 12.0 + strip * 4.5;
                byte r = (byte)Math.Clamp(250 + delta, 232, 255);
                byte g = (byte)Math.Clamp(246 + delta * 0.95, 226, 255);
                byte b = (byte)Math.Clamp(236 + delta * 0.9, 212, 252);
                int idx = (y * sz + x) * 4;
                pixels[idx + 0] = b;
                pixels[idx + 1] = g;
                pixels[idx + 2] = r;
                pixels[idx + 3] = 255;
            }
        }
        var wb = new WriteableBitmap(sz, sz, 96, 96, PixelFormats.Bgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, sz, sz), pixels, sz * 4, 0);
        wb.Freeze();

        var brush = new ImageBrush(wb)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 520, 520),
            ViewportUnits = BrushMappingMode.Absolute
        };
        brush.Freeze();
        return brush;
    }

    // ==================== MAIN 60 FPS LOGO JA PAPEL RECORTADO RENDERER ====================
    private void RenderJaPaperCraft(DrawingContext dc, double w, double h)
    {
        double e = Math.Clamp(_entranceProgress, 0.0, 1.0);
        // Snappy 28-step craft assembly during entrance ("pa-pa"), silky smooth once settled!
        double qE = e >= 0.999 ? 1.0 : Math.Floor(e * 28.0) / 28.0;
        double liveT = _liveTimeSeconds;
        double shakeAmt = Math.Clamp(_options.JaMotionIntensity, 0, 100) / 100.0;
        bool showText = _options.JaShowText;

        int calmStep = (int)Math.Floor(liveT * 7.0);
        double scaleRef = h / 720.0;
        double microX = Math.Cos(calmStep * 1.7) * 2.4 * scaleRef * shakeAmt;
        double microY = Math.Sin(calmStep * 2.1) * 2.6 * scaleRef * shakeAmt;
        double microRotDeg = (Math.Sin(calmStep * 1.9) * 0.022 * 180.0 / Math.PI) * shakeAmt;
        double gentleFloatY = Math.Sin(liveT * 1.65) * 4.5 * scaleRef;

        double jaStartY = h * 0.485;
        double jaFinalY = showText ? h * 0.340 : h * 0.485;
        double jaStartW = 450.0 * (w / 1280.0);
        double jaTargetW = (showText ? 384.0 : 450.0) * (w / 1280.0);
        double liftP = showText ? EaseOutCubic(SmoothStepRange(0.64, 0.98, e)) : 0.0;
        double settleBlend = SmoothStepRange(0.76, 1.0, e);

        double curY = Lerp(jaStartY, jaFinalY, liftP) + (gentleFloatY + microY) * settleBlend;
        double curX = w * 0.5 + microX * settleBlend;
        double curW = Lerp(jaStartW, jaTargetW, liftP);

        double bgAlpha = SmoothStepRange(0.50, 0.62, qE);
        double bgPopScale = Lerp(0.92, 1.0, EaseOutBack(SmoothStepRange(0.50, 0.72, qE)));
        double rayCenterY = Lerp(jaStartY, jaFinalY, liftP);
        double rayRx = Lerp(276.0, showText ? 236.0 : 276.0, liftP) * (w / 1280.0);
        double rayRy = Lerp(192.0, showText ? 152.0 : 192.0, liftP) * (h / 720.0);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            // 1. Clean royal-cobalt paper-craft backdrop with halftone, gentle rays & stars (ZERO corner squares!)
            if (bgAlpha > 0.004)
                DrawJaCleanPaperBackdrop(dc, w, h, bgAlpha, bgPopScale, 0.0, 0.0, rayCenterY, rayRx, rayRy, liveT, shakeAmt);

            // 2. Logo JA piece-by-piece assembly ("pa-pa") -> stays centered with white Papel Maché border!
            double pHalves = EaseOutBack(SmoothStepRange(0.02, 0.26, qE));
            double blueOffX = Lerp(-1150.0, 0.0, pHalves);
            double yellowOffX = Lerp(1150.0, 0.0, pHalves);
            double crossA = qE >= 0.24 ? 1.0 : 0.0;
            double globeA = qE >= 0.30 ? 1.0 : 0.0;
            double jaA = qE >= 0.36 ? 1.0 : 0.0;
            double angelsA = qE >= 0.42 ? 1.0 : 0.0;
            double ringA = qE >= 0.46 ? 1.0 : 0.0;
            bool showBorder = qE >= 0.50;

            double popScale = (qE >= 0.50 && qE < 0.68)
                ? Lerp(1.10, 1.0, EaseOutCubic(SmoothStepRange(0.50, 0.68, qE)))
                : 1.0;

            double sheen = e < 0.999
                ? SmoothStepRange(0.60, 0.94, e)
                : ComputeJaPeriodicSheen(liveT);

            if (qE > 0.01)
            {
                DrawJaLogoSticker(dc, curX, curY, curW * popScale, microRotDeg * settleBlend, 1.0,
                    showBorder, blueOffX, yellowOffX, crossA, globeA, jaA, angelsA, ringA, sheen);
            }

            // 3. Optional pure-white Advent Sans typography ("Jóvenes Adventistas" + local church name)
            if (showText)
            {
                double titleRev = EaseOutCubic(SmoothStepRange(0.68, 0.90, e));
                double localRev = EaseOutCubic(SmoothStepRange(0.78, 0.98, e));
                DrawJaJovenesTypography(dc, w, h, titleRev, localRev, gentleFloatY * 0.35 * settleBlend);
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    // ==================== DEDICATED LOGO JA EXIT (01 · DESARMADO EN REVERSA SIN FONDO) ====================
    private void RenderJaPaperCraftExit(DrawingContext dc, double w, double h)
    {
        double x = Math.Clamp(_exitProgress, 0.0, 1.0);
        if (x >= 0.999) return;

        double qX = x >= 0.999 ? 1.0 : Math.Floor(x * 26.0) / 26.0;
        double liveT = _liveTimeSeconds;
        double shakeAmt = Math.Clamp(_options.JaMotionIntensity, 0, 100) / 100.0;
        bool showText = _options.JaShowText;

        double jaFinalY = showText ? h * 0.340 : h * 0.485;
        double jaTargetW = (showText ? 384.0 : 450.0) * (w / 1280.0);
        double rayRx = (showText ? 236.0 : 276.0) * (w / 1280.0);
        double rayRy = (showText ? 152.0 : 192.0) * (h / 720.0);

        // 1. Backdrop retracts cleanly first (0.06 -> 0.30), revealing incoming scene while Logo JA remains sin fondo!
        double bgFade = 1.0 - SmoothStepRange(0.06, 0.30, qX);
        double bgExpand = Lerp(1.0, 1.12, EaseOutCubic(SmoothStepRange(0.06, 0.30, qX)));
        double starExpand = EaseOutCubic(SmoothStepRange(0.02, 0.32, x)) * 0.70;

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            if (bgFade > 0.004)
                DrawJaCleanPaperBackdrop(dc, w, h, bgFade, bgExpand, 0.0, starExpand, jaFinalY, rayRx, rayRy, liveT, shakeAmt);

            if (showText)
            {
                double localRev = 1.0 - EaseOutCubic(SmoothStepRange(0.0, 0.18, x));
                double titleRev = 1.0 - EaseOutCubic(SmoothStepRange(0.04, 0.22, x));
                DrawJaJovenesTypography(dc, w, h, titleRev, localRev, 0.0);
            }

            // 2. Pieces unpack in crisp reverse "pa-pa" order over the live incoming scene!
            bool showBorder = qX < 0.26;
            double ringA = qX < 0.34 ? 1.0 : 0.0;
            double angelsOut = EaseInCubic(SmoothStepRange(0.32, 0.56, qX));
            double angelsA = 1.0 - SmoothStepRange(0.42, 0.58, qX);
            double jaA = qX < 0.44 ? 1.0 : 0.0;
            double globeA = qX < 0.52 ? 1.0 : 0.0;
            double crossA = qX < 0.60 ? 1.0 : 0.0;
            double halvesOut = EaseInBack(SmoothStepRange(0.56, 0.96, qX), 1.10);
            double halvesA = 1.0 - SmoothStepRange(0.84, 0.98, qX);

            if (halvesA > 0.004)
            {
                DrawJaLogoSticker(dc, w * 0.5, jaFinalY, jaTargetW, 0.0, halvesA,
                    showBorder, -halvesOut * 1250.0, halvesOut * 1250.0,
                    crossA, globeA, jaA, angelsA, ringA, sheen: -1.0,
                    angelTopOx: angelsOut * 480.0, angelMidOx: angelsOut * 620.0, angelBotOx: angelsOut * 540.0);
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private static void DrawJaCleanPaperBackdrop(DrawingContext dc, double w, double h,
        double bgAlpha, double bgPopScale, double peelY, double starExpand, double rayCenterY, double rayRx, double rayRy,
        double liveT, double shakeAmt)
    {
        int calmStep = (int)Math.Floor(liveT * 6.0);
        double scaleX = w / 1280.0;
        double scaleY = h / 720.0;

        dc.PushOpacity(Math.Clamp(bgAlpha, 0.0, 1.0));
        var tg = new TransformGroup();
        tg.Children.Add(new ScaleTransform(bgPopScale, bgPopScale, w * 0.5, h * 0.5));
        tg.Children.Add(new TranslateTransform(0, peelY));
        dc.PushTransform(tg);
        try
        {
            // Royal-cobalt paper radial gradient
            var bgGrad = new RadialGradientBrush
            {
                Center = new Point(0.5, rayCenterY / Math.Max(1.0, h)),
                GradientOrigin = new Point(0.5, rayCenterY / Math.Max(1.0, h)),
                RadiusX = 0.74,
                RadiusY = 0.88
            };
            bgGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x1F, 0x54, 0xA0), 0.0));
            bgGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x16, 0x3B, 0x74), 0.58));
            bgGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x0E, 0x23, 0x48), 1.0));
            bgGrad.Freeze();
            dc.DrawRectangle(bgGrad, null, new Rect(0, 0, w, h));

            // Soft spotlight behind Logo JA
            var spot = new RadialGradientBrush
            {
                Center = new Point(0.5, rayCenterY / Math.Max(1.0, h)),
                GradientOrigin = new Point(0.5, rayCenterY / Math.Max(1.0, h)),
                RadiusX = 0.34,
                RadiusY = 0.48
            };
            spot.GradientStops.Add(new GradientStop(Color.FromArgb(48, 110, 210, 255), 0.0));
            spot.GradientStops.Add(new GradientStop(Color.FromArgb(20, 255, 224, 120), 0.55));
            spot.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
            spot.Freeze();
            dc.DrawRectangle(spot, null, new Rect(0, 0, w, h));

            // Gentle drifting halftone dots
            double dotSp = Math.Max(28.0, 54.0 * scaleX);
            double dotR = Math.Max(1.5, 3.0 * scaleX);
            double shiftX = (liveT * 12.0 * scaleX) % dotSp;
            double shiftY = (liveT * 7.0 * scaleY) % dotSp;
            for (double y = -dotSp + shiftY; y < h + dotSp; y += dotSp)
                for (double x = -dotSp + shiftX; x < w + dotSp; x += dotSp)
                    dc.DrawEllipse(JaHalftoneBrush, null, new Point(x, y), dotR, dotR);

            // Subtle chalk sunburst ticks around the logo
            double tickRotRad = liveT * 0.06 + Math.Sin(calmStep * 0.9) * 0.015 * shakeAmt;
            var rayPen = FreezePen(Color.FromArgb(122, 255, 242, 185), Math.Max(1.6, 4.0 * scaleY));
            dc.PushTransform(new TranslateTransform(w * 0.5, rayCenterY));
            dc.PushTransform(new RotateTransform(tickRotRad * 180.0 / Math.PI));
            try
            {
                for (int i = 0; i < 12; i++)
                {
                    double a = (i / 12.0) * Math.PI * 2.0;
                    double r1 = 1.0 + (i % 2) * 0.06 + starExpand * 0.55;
                    double r2 = r1 + 0.11 + Math.Sin(liveT * 1.8 + i) * 0.014;
                    dc.DrawLine(rayPen,
                        new Point(Math.Cos(a) * rayRx * r1, Math.Sin(a) * rayRy * r1),
                        new Point(Math.Cos(a) * rayRx * r2, Math.Sin(a) * rayRy * r2));
                }
            }
            finally
            {
                dc.Pop();
                dc.Pop();
            }

            // Joyful floating paper stars (ZERO corner squares!)
            for (int i = 0; i < JaStars.Length; i++)
            {
                var s = JaStars[i];
                double floatY = Math.Sin(liveT * 1.35 + s.Phase) * 6.0 * scaleY;
                double floatX = Math.Cos(liveT * 0.95 + s.Phase) * 4.0 * scaleX;
                double msX = Math.Sin(calmStep * 1.7 + i * 3.1) * 2.2 * scaleX * shakeAmt;
                double msY = Math.Cos(calmStep * 1.4 + i * 2.3) * 2.2 * scaleY * shakeAmt;
                double rotDeg = (s.BaseRot + Math.Sin(liveT * 1.1 + s.Phase) * 0.08 + Math.Sin(calmStep * 1.1 + i) * 0.025 * shakeAmt + starExpand * 1.4) * 180.0 / Math.PI;
                double pulse = 1.0 + Math.Sin(liveT * 2.0 + s.Phase) * 0.07;
                double sr = s.R * scaleY * pulse;
                double baseSx = s.X * w + floatX + msX;
                double baseSy = s.Y * h + floatY + msY;
                double sx = baseSx + (baseSx - w * 0.5) * starExpand * 0.9;
                double sy = baseSy + (baseSy - rayCenterY) * starExpand * 0.9;
                var geo = s.FivePoint ? JaStar5Geometry : JaStar4Geometry;

                if (s.Outline)
                {
                    var shTf = new TransformGroup();
                    shTf.Children.Add(new ScaleTransform(sr, sr));
                    shTf.Children.Add(new RotateTransform(rotDeg));
                    shTf.Children.Add(new TranslateTransform(sx + 2.0 * scaleX, sy + 6.0 * scaleY));
                    dc.PushTransform(shTf);
                    dc.DrawGeometry(JaStarShadowBrush, null, geo);
                    dc.Pop();
                }

                var tf = new TransformGroup();
                tf.Children.Add(new ScaleTransform(sr, sr));
                tf.Children.Add(new RotateTransform(rotDeg));
                tf.Children.Add(new TranslateTransform(sx, sy));
                dc.PushTransform(tf);
                dc.DrawGeometry(s.Fill, s.Outline ? JaStarWhitePen : null, geo);
                dc.Pop();
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawJaLogoSticker(DrawingContext dc, double cx, double cy, double targetW, double rotDeg, double alpha,
        bool showBorder, double blueOffX, double yellowOffX, double crossA, double globeA, double jaA, double angelsA, double ringA, double sheen,
        double angelTopOx = 0.0, double angelMidOx = 0.0, double angelBotOx = 0.0)
    {
        if (alpha <= 0.004 || targetW < 1.0) return;
        double scale = targetW / JaSvgW;

        dc.PushOpacity(Math.Clamp(alpha, 0.0, 1.0));
        var rootTf = new TransformGroup();
        rootTf.Children.Add(new TranslateTransform(-JaSvgCx, -JaSvgCy));
        rootTf.Children.Add(new ScaleTransform(scale, scale));
        if (Math.Abs(rotDeg) > 0.001) rootTf.Children.Add(new RotateTransform(rotDeg));
        rootTf.Children.Add(new TranslateTransform(cx, cy));
        dc.PushTransform(rootTf);
        try
        {
            // 1. Handmade organic Papel Maché white sticker border (drop shadow + warm thickness rim + textured craft white)
            if (showBorder)
            {
                dc.PushTransform(new TranslateTransform(26.0, 56.0));
                dc.DrawGeometry(JaMacheShadowBrush, null, JaMacheBorderGeometry);
                dc.Pop();

                dc.PushTransform(new TranslateTransform(14.0, 22.0));
                dc.DrawGeometry(JaMacheRimBrush, null, JaMacheBorderGeometry);
                dc.Pop();

                dc.DrawGeometry(JaMacheBaseBrush, null, JaMacheBorderGeometry);
                dc.PushOpacity(0.65);
                dc.DrawGeometry(JaMacheTextureBrush.Value, null, JaMacheBorderGeometry);
                dc.Pop();
                dc.DrawGeometry(JaMacheVolumeBrush, JaMacheHighlightPen, JaMacheBorderGeometry);
            }

            // 2. Yellow & Blue halves
            if (Math.Abs(yellowOffX) > 0.1)
            {
                dc.PushTransform(new TranslateTransform(yellowOffX, 0));
                dc.DrawGeometry(JaYellowBrush, null, JaGeoYellowHalf);
                dc.Pop();
            }
            else
            {
                dc.DrawGeometry(JaYellowBrush, null, JaGeoYellowHalf);
            }

            if (Math.Abs(blueOffX) > 0.1)
            {
                dc.PushTransform(new TranslateTransform(blueOffX, 0));
                dc.DrawGeometry(JaBlueBrush, null, JaGeoBlueHalf);
                dc.Pop();
            }
            else
            {
                dc.DrawGeometry(JaBlueBrush, null, JaGeoBlueHalf);
            }

            // 3. Globe latitude & longitude lines
            if (globeA > 0.01)
            {
                dc.PushOpacity(globeA);
                if (Math.Abs(blueOffX) > 0.1) dc.PushTransform(new TranslateTransform(blueOffX, 0));
                foreach (var lat in JaGeoLats) dc.DrawGeometry(JaInkBrush, null, lat);
                foreach (var lon in JaGeoLons) dc.DrawGeometry(JaInkBrush, null, lon);
                if (Math.Abs(blueOffX) > 0.1) dc.Pop();
                dc.Pop();
            }

            // 4. Center Cross
            if (crossA > 0.01)
            {
                dc.PushOpacity(crossA);
                dc.DrawGeometry(JaInkBrush, null, JaGeoCrossV);
                dc.DrawGeometry(JaInkBrush, null, JaGeoCrossH);
                dc.Pop();
            }

            // 5. JA Letters
            if (jaA > 0.01)
            {
                dc.PushOpacity(jaA);
                if (Math.Abs(blueOffX) > 0.1) dc.PushTransform(new TranslateTransform(blueOffX, 0));
                dc.DrawGeometry(JaInkBrush, null, JaGeoLetters);
                if (Math.Abs(blueOffX) > 0.1) dc.Pop();
                dc.Pop();
            }

            // 6. Three Angels (with optional per-angel staggered exit offset!)
            if (angelsA > 0.01)
            {
                dc.PushOpacity(angelsA);
                DrawAngelWithOffset(dc, JaGeoAngelTop, yellowOffX + angelTopOx);
                DrawAngelWithOffset(dc, JaGeoAngelMid, yellowOffX + angelMidOx);
                DrawAngelWithOffset(dc, JaGeoAngelBot, yellowOffX + angelBotOx);
                dc.Pop();
            }

            // 7. Diagonal glossy sheen clipped strictly inside the JA oval
            if (sheen > -0.35 && sheen < 1.35)
            {
                dc.PushClip(JaGeoOvalClip);
                try
                {
                    double sxPos = Lerp(-550.0, JaSvgW + 550.0, sheen);
                    var sheenBrush = new LinearGradientBrush
                    {
                        MappingMode = BrushMappingMode.Absolute,
                        StartPoint = new Point(sxPos - 250.0, 0),
                        EndPoint = new Point(sxPos + 250.0, 320.0)
                    };
                    sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0));
                    sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(112, 255, 255, 255), 0.5));
                    sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
                    dc.DrawRectangle(sheenBrush, null, new Rect(0, 0, JaSvgW, JaSvgH));
                }
                finally
                {
                    dc.Pop();
                }
            }

            // 8. Outer Oval Ring
            if (ringA > 0.01)
            {
                dc.PushOpacity(ringA);
                dc.DrawGeometry(JaInkBrush, null, JaGeoOuterRing);
                dc.Pop();
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private void DrawJaJovenesTypography(DrawingContext dc, double w, double h, double titleRev, double localRev, double subtleFloatY)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double scaleY = h / 720.0;
        double baseX = w * 0.5;
        double tyBase = h * 0.612 + subtleFloatY;

        // 1. "Jóvenes Adventistas" — pure white Advent Sans sliding up cleanly from clip mask
        if (titleRev > 0.004)
        {
            double titleSize = Math.Max(14.0, 62.0 * scaleY);
            double slideY = (1.0 - titleRev) * (28.0 * scaleY);
            if (_jaTitleFt is null || Math.Abs(_jaTitleSize - titleSize) > 0.05 || Math.Abs(_jaTitleDpi - dpi) > 0.001)
            {
                _jaTitleFt = new FormattedText("Jóvenes Adventistas", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    JaTitleTypeface, titleSize, Brushes.White, dpi);
                _jaTitleShadowFt = new FormattedText("Jóvenes Adventistas", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    JaTitleTypeface, titleSize, JaTextShadowBrush, dpi);
                _jaTitleSize = titleSize;
                _jaTitleDpi = dpi;
            }
            var titleFt = _jaTitleFt;
            var shadowFt = _jaTitleShadowFt!;

            double xPos = baseX - titleFt.Width * 0.5;
            double yPos = tyBase + slideY;
            var clipRect = new Rect(baseX - Math.Max(w * 0.42, titleFt.Width * 0.58), tyBase - 14.0 * scaleY,
                Math.Max(w * 0.84, titleFt.Width * 1.16), titleFt.Height + 28.0 * scaleY);
            var clipGeo = new RectangleGeometry(clipRect);
            clipGeo.Freeze();

            dc.PushClip(clipGeo);
            try
            {
                dc.PushOpacity(titleRev);
                dc.DrawText(shadowFt, new Point(xPos, yPos + 4.0 * scaleY));
                dc.DrawText(titleFt, new Point(xPos, yPos));
                dc.Pop();
            }
            finally
            {
                dc.Pop();
            }
        }

        // 2. Local church name ("Batey Ginebra") — matching pure white Advent Sans
        var localName = _options.ChurchName?.Trim() ?? "";
        if (localRev > 0.004 && localName.Length > 0)
        {
            double localSize = Math.Max(12.0, 44.0 * scaleY);
            double slideY = (1.0 - localRev) * (18.0 * scaleY);
            if (_jaLocalFt is null || !string.Equals(_jaLocalKey, localName, StringComparison.Ordinal)
                || Math.Abs(_jaLocalSize - localSize) > 0.05 || Math.Abs(_jaLocalDpi - dpi) > 0.001)
            {
                _jaLocalFt = new FormattedText(localName, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    JaLocalTypeface, localSize, Brushes.White, dpi);
                _jaLocalShadowFt = new FormattedText(localName, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    JaLocalTypeface, localSize, JaTextShadowBrush, dpi);
                _jaLocalKey = localName;
                _jaLocalSize = localSize;
                _jaLocalDpi = dpi;
            }
            var localFt = _jaLocalFt;
            var localShadow = _jaLocalShadowFt!;

            double topBand = tyBase + 76.0 * scaleY;
            double xPos = baseX - localFt.Width * 0.5;
            double yPos = topBand + slideY;
            var clipRect = new Rect(baseX - Math.Max(w * 0.38, localFt.Width * 0.58), topBand - 12.0 * scaleY,
                Math.Max(w * 0.76, localFt.Width * 1.16), localFt.Height + 26.0 * scaleY);
            var clipGeo = new RectangleGeometry(clipRect);
            clipGeo.Freeze();

            dc.PushClip(clipGeo);
            try
            {
                dc.PushOpacity(localRev);
                dc.DrawText(localShadow, new Point(xPos, yPos + 3.0 * scaleY));
                dc.Pop();
                dc.PushOpacity(0.95 * localRev);
                dc.DrawText(localFt, new Point(xPos, yPos));
                dc.Pop();
            }
            finally
            {
                dc.Pop();
            }
        }
    }

    private FormattedText? _jaTitleFt, _jaTitleShadowFt, _jaLocalFt, _jaLocalShadowFt;
    private string _jaLocalKey = "";
    private double _jaTitleSize, _jaTitleDpi, _jaLocalSize, _jaLocalDpi;

    private static void DrawAngelWithOffset(DrawingContext dc, Geometry angelGeo, double ox)
    {
        if (Math.Abs(ox) > 0.1)
        {
            dc.PushTransform(new TranslateTransform(ox, 0));
            dc.DrawGeometry(JaInkBrush, null, angelGeo);
            dc.Pop();
        }
        else
        {
            dc.DrawGeometry(JaInkBrush, null, angelGeo);
        }
    }

    private static double ComputeJaPeriodicSheen(double liveT)
    {
        double cycle = (liveT + 1.2) % 4.6;
        return cycle < 0.85 ? cycle / 0.85 : -1.0;
    }

    private static double EaseInCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t * t * t;
    }

    private static double EaseInBack(double t, double s = 1.35)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return (s + 1.0) * t * t * t - s * t * t;
    }
}
