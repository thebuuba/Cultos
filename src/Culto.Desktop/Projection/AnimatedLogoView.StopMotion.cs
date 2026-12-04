using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Culto.Desktop.Projection;

public sealed partial class AnimatedLogoView
{
    private const double StopMotionPumDurationSeconds = 0.32;

    private sealed class StopMotionPalette
    {
        public required Color PaperBase { get; init; }
        public required Color PaperMid { get; init; }
        public required SolidColorBrush Cut1 { get; init; }
        public required SolidColorBrush Cut2 { get; init; }
        public required SolidColorBrush Cut3 { get; init; }
        public required SolidColorBrush Cut4 { get; init; }
        public required SolidColorBrush Cut5 { get; init; }
        public required SolidColorBrush Cut6 { get; init; }
        public required SolidColorBrush Tape { get; init; }
        public required Color ChalkColor { get; init; }
        public required Color AccentColor { get; init; }
        public required Color Accent2Color { get; init; }
        public required SolidColorBrush Halftone { get; init; }
        public required Color ImpactColor { get; init; }
        public required RadialGradientBrush BaseGradient { get; init; }
    }

    private static readonly StopMotionPalette RoyalPaperPalette = BuildPalette(
        paperBase: Color.FromRgb(0x16, 0x24, 0x42),
        paperMid:  Color.FromRgb(0x1D, 0x32, 0x58),
        cut1: Color.FromRgb(0x0F, 0x4C, 0x5C),
        cut2: Color.FromRgb(0xB8, 0x4A, 0x1E),
        cut3: Color.FromRgb(0xD9, 0x8A, 0x18),
        cut4: Color.FromRgb(0x23, 0x3B, 0x6E),
        cut5: Color.FromRgb(0x9A, 0x34, 0x12),
        cut6: Color.FromRgb(0x1A, 0x5F, 0x70),
        tape: Color.FromArgb(56, 245, 222, 179),
        chalk: Color.FromRgb(0xFE, 0xF3, 0xC7),
        accent: Color.FromRgb(0xFB, 0xBF, 0x24),
        accent2: Color.FromRgb(0xFB, 0x71, 0x85),
        halftone: Color.FromArgb(31, 254, 243, 199),
        impact: Color.FromRgb(0xFD, 0xE6, 0x8A));

    private static readonly StopMotionPalette EarthOlivePalette = BuildPalette(
        paperBase: Color.FromRgb(0x21, 0x1C, 0x18),
        paperMid:  Color.FromRgb(0x2C, 0x25, 0x1F),
        cut1: Color.FromRgb(0x3F, 0x5A, 0x2B),
        cut2: Color.FromRgb(0xA8, 0x4E, 0x1C),
        cut3: Color.FromRgb(0xCA, 0x8A, 0x1B),
        cut4: Color.FromRgb(0x4E, 0x5D, 0x38),
        cut5: Color.FromRgb(0x7C, 0x3A, 0x1D),
        cut6: Color.FromRgb(0x36, 0x4D, 0x2A),
        tape: Color.FromArgb(61, 235, 214, 178),
        chalk: Color.FromRgb(0xFE, 0xF3, 0xC7),
        accent: Color.FromRgb(0xF5, 0x9E, 0x0B),
        accent2: Color.FromRgb(0xA3, 0xE6, 0x35),
        halftone: Color.FromArgb(28, 253, 230, 138),
        impact: Color.FromRgb(0xFC, 0xD3, 0x4D));

    private static readonly StopMotionPalette CoralPopPalette = BuildPalette(
        paperBase: Color.FromRgb(0x1A, 0x15, 0x42),
        paperMid:  Color.FromRgb(0x25, 0x1D, 0x5B),
        cut1: Color.FromRgb(0x0E, 0x74, 0x90),
        cut2: Color.FromRgb(0xD9, 0x2D, 0x5C),
        cut3: Color.FromRgb(0xEA, 0x8C, 0x15),
        cut4: Color.FromRgb(0x6D, 0x28, 0xD9),
        cut5: Color.FromRgb(0xBE, 0x18, 0x5D),
        cut6: Color.FromRgb(0x0C, 0x62, 0x7A),
        tape: Color.FromArgb(56, 255, 237, 213),
        chalk: Color.FromRgb(0xFF, 0xF7, 0xED),
        accent: Color.FromRgb(0xFA, 0xCC, 0x15),
        accent2: Color.FromRgb(0x38, 0xBD, 0xF8),
        halftone: Color.FromArgb(31, 255, 255, 255),
        impact: Color.FromRgb(0xFD, 0xE0, 0x47));

    private static readonly SolidColorBrush PaperShadowNear = FreezeBrush(Color.FromArgb(72, 0, 0, 0));
    private static readonly SolidColorBrush PaperShadowFar = FreezeBrush(Color.FromArgb(36, 0, 0, 0));
    private static readonly SolidColorBrush PaperDeckleRim = FreezeBrush(Color.FromArgb(62, 255, 248, 232));
    private static readonly Pen PaperBevelPen = FreezePen(Color.FromArgb(36, 255, 252, 242), 1.5);
    private static readonly SolidColorBrush StarShadowBrush = FreezeBrush(Color.FromArgb(84, 0, 0, 0));
    private static readonly RadialGradientBrush CenterPaperSpotlight = BuildCenterSpotlight();
    private static readonly Lazy<ImageBrush[]> PaperGrainBrushes = new(BuildPaperGrainBrushes);

    private static StopMotionPalette BuildPalette(
        Color paperBase, Color paperMid,
        Color cut1, Color cut2, Color cut3, Color cut4, Color cut5, Color cut6,
        Color tape, Color chalk, Color accent, Color accent2, Color halftone, Color impact)
    {
        var bgGrad = new RadialGradientBrush(paperMid, paperBase)
        {
            Center = new Point(0.5, 0.42),
            GradientOrigin = new Point(0.5, 0.42),
            RadiusX = 0.78,
            RadiusY = 0.78
        };
        bgGrad.Freeze();
        return new StopMotionPalette
        {
            PaperBase = paperBase,
            PaperMid = paperMid,
            Cut1 = FreezeBrush(cut1),
            Cut2 = FreezeBrush(cut2),
            Cut3 = FreezeBrush(cut3),
            Cut4 = FreezeBrush(cut4),
            Cut5 = FreezeBrush(cut5),
            Cut6 = FreezeBrush(cut6),
            Tape = FreezeBrush(tape),
            ChalkColor = chalk,
            AccentColor = accent,
            Accent2Color = accent2,
            Halftone = FreezeBrush(halftone),
            ImpactColor = impact,
            BaseGradient = bgGrad
        };
    }

    private static SolidColorBrush FreezeBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen FreezePen(Color c, double thickness)
    {
        var p = new Pen(FreezeBrush(c), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        return p;
    }

    private static RadialGradientBrush BuildCenterSpotlight()
    {
        var g = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.44),
            GradientOrigin = new Point(0.5, 0.34),
            RadiusX = 0.56,
            RadiusY = 0.64
        };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(36, 255, 244, 214), 0.0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(10, 255, 244, 214), 0.55));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(62, 0, 0, 0), 1.0));
        g.Freeze();
        return g;
    }

    // ==================== 4 PRE-BAKED FIBROUS CARDSTOCK PAPER GRAIN TILES (REAL 12 FPS PAPER BOIL!) ====================
    private static ImageBrush[] BuildPaperGrainBrushes()
    {
        const int sz = 256;
        var result = new ImageBrush[4];
        for (int k = 0; k < 4; k++)
        {
            var px = new byte[sz * sz * 4];
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    double n1 = Hash2(x + k * 313, y + k * 571);
                    double n2 = Hash2((x >> 1) + k * 117, (y >> 1) + k * 211);
                    double v = n1 * 0.65 + n2 * 0.35;
                    byte bright = v > 0.5 ? (byte)255 : (byte)0;
                    double alpha = Math.Abs(v - 0.5) * 44.0 / 255.0;
                    byte ab = (byte)Math.Clamp((int)Math.Round(alpha * 255.0), 0, 255);
                    byte premul = (byte)Math.Round(bright * alpha);
                    int idx = (y * sz + x) * 4;
                    px[idx + 0] = premul;
                    px[idx + 1] = premul;
                    px[idx + 2] = premul;
                    px[idx + 3] = ab;
                }
            }

            // Stamp 42 tiny cotton cardstock fibers directly into the pixel buffer!
            for (int f = 0; f < 42; f++)
            {
                double fx = Hash2(f, k * 19 + 1) * sz;
                double fy = Hash2(f, k * 19 + 2) * sz;
                double ang = Hash2(f, k * 19 + 3) * Math.PI * 2.0;
                int len = 4 + (int)(Hash2(f, k * 19 + 4) * 10.0);
                bool light = (f & 1) == 0;
                double ca = Math.Cos(ang), sa = Math.Sin(ang);
                for (int step = 0; step <= len; step++)
                {
                    int ix = ((int)Math.Round(fx + ca * step)) & 255;
                    int iy = ((int)Math.Round(fy + sa * step)) & 255;
                    int idx = (iy * sz + ix) * 4;
                    if (light)
                    {
                        px[idx + 0] = (byte)Math.Min(255, px[idx + 0] + 22);
                        px[idx + 1] = (byte)Math.Min(255, px[idx + 1] + 22);
                        px[idx + 2] = (byte)Math.Min(255, px[idx + 2] + 24);
                        px[idx + 3] = (byte)Math.Min(255, px[idx + 3] + 24);
                    }
                    else
                    {
                        px[idx + 3] = (byte)Math.Min(255, px[idx + 3] + 26);
                    }
                }
            }

            var wb = new WriteableBitmap(sz, sz, 96, 96, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, sz, sz), px, sz * 4, 0);
            wb.Freeze();

            var brush = new ImageBrush(wb)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, sz, sz),
                ViewportUnits = BrushMappingMode.Absolute,
                Opacity = 0.50
            };
            brush.Freeze();
            result[k] = brush;
        }
        return result;
    }

    // ==================== STOP-MOTION INTEGRATED CLOCK: FULL FPS -> SMOOTH WIND-DOWN -> ¡PUM! -> CLEAN PAUSE ====================
    private static (int StepFrame, double StepTime, double PumProgress, bool IsPaused) EvaluateStopMotionClock(
        double rawTimeSeconds, int fps, int pauseAfterSeconds)
    {
        double f = Math.Clamp(fps, 8, 20);
        if (pauseAfterSeconds <= 0)
        {
            int sf = (int)Math.Floor(rawTimeSeconds * f);
            return (sf, sf / f, 0.0, false);
        }

        double pauseSec = pauseAfterSeconds;
        double rampDuration = Math.Min(6.0, Math.Max(2.5, pauseSec * 0.25));
        double rampStart = Math.Max(2.0, pauseSec - rampDuration);

        if (rawTimeSeconds <= rampStart)
        {
            int sf = (int)Math.Floor(rawTimeSeconds * f);
            return (sf, sf / f, 0.0, false);
        }

        if (rawTimeSeconds < pauseSec)
        {
            // Smooth quadratic deceleration r(u) = f * (1 - u)^2 integrated analytically:
            // integral = f * D * (1 - (1 - u)^3) / 3 — monotonically winds down from 12 FPS -> 0 FPS!
            double u = Math.Clamp((rawTimeSeconds - rampStart) / rampDuration, 0.0, 1.0);
            double oneMinusU = 1.0 - u;
            double decelSteps = f * rampDuration * (1.0 - oneMinusU * oneMinusU * oneMinusU) / 3.0;
            double totalSteps = rampStart * f + decelSteps;
            int sf = (int)Math.Floor(totalSteps);
            return (sf, sf / f, 0.0, false);
        }

        // Exact final resting step frame when it hits pauseSec!
        int finalStep = (int)Math.Floor(rampStart * f + f * rampDuration / 3.0);
        double elapsedAfterPause = rawTimeSeconds - pauseSec;
        if (elapsedAfterPause < StopMotionPumDurationSeconds)
        {
            double pumT = Math.Clamp(elapsedAfterPause / StopMotionPumDurationSeconds, 0.0, 1.0);
            return (finalStep, finalStep / f, pumT, false);
        }

        return (finalStep, finalStep / f, 0.0, true);
    }

    // ==================== MAIN 1:1 STOP-MOTION RENDERER ====================
    private void RenderStopMotion(DrawingContext dc, double w, double h)
    {
        if (_symbol is null) return;

        var pal = _options.StopMotionTheme switch
        {
            "EarthOlive" => EarthOlivePalette,
            "CoralPop" => CoralPopPalette,
            _ => RoyalPaperPalette
        };

        int stopFps = Math.Clamp(_options.StopMotionFps, 8, 20);
        double durSec = Math.Max(0.4, _options.EntranceMilliseconds / 1000.0);
        int totalFrames = Math.Max(12, (int)Math.Round(durSec * stopFps));
        double p = _entranceProgress >= 0.999
            ? 1.0
            : Math.Floor(Math.Clamp(_entranceProgress, 0.0, 1.0) * totalFrames) / totalFrames;

        var (stepFrame, stepTime, pumProgress, isAutoPaused) = EvaluateStopMotionClock(
            _liveTimeSeconds, stopFps, _options.StopMotionPauseAfterSeconds);

        bool flatSpin = string.Equals(_options.StopMotionSpinMode, "Flat", StringComparison.OrdinalIgnoreCase);
        bool showText = _options.ShowChurchText;

        // 1) Entra un poco grande SIN FONDO (0.00 -> 0.18)
        double entryRaw = SmoothStepRange(0.0, 0.18, p);
        double entryEase = EaseOutBack(entryRaw);
        double entryOpacity = SmoothStepRange(0.0, 0.05, p);

        // 2) EXACTLY 3 FAST SPINS (0.18 -> 0.52) = 3 * 2*PI = 1080 deg!
        double spinT = Math.Clamp((p - 0.18) / 0.34, 0.0, 1.0);
        double spinEase = EaseInOutSine(spinT);
        double spinAngle = spinEase * Math.PI * 6.0;
        bool isSpinning = p >= 0.18 && p <= 0.52;

        // 3) ¡PAM! Se ancla firme en su lugar (0.52 -> 0.61) — ZERO bounce after anchor!
        double anticipation = SmoothStepRange(0.50, 0.545, p) * (1.0 - SmoothStepRange(0.545, 0.57, p));
        double anchorEase = EaseInExpo(SmoothStepRange(0.54, 0.60, p));

        // Stepped stop-motion impact punch right at ¡PAM! (p = 0.585 -> 0.72)
        double camX = 0, camY = 0;
        double impactBurst = Math.Clamp((p - 0.585) / 0.13, 0.0, 1.0);
        if (p >= 0.585 && p < 0.72)
        {
            double decay = Math.Pow(1.0 - impactBurst, 2.0);
            camX = (Hash2(stepFrame, 11) - 0.5) * (24.0 / 1280.0 * w) * decay;
            camY = (Hash2(stepFrame, 22) - 0.5) * (20.0 / 720.0 * h) * decay;
        }

        // Tactile living stop-motion micro-wiggle once anchored (locks completely still when auto-paused!)
        double settled = SmoothStepRange(0.66, 0.78, p);
        double boilWeight = (isAutoPaused || pumProgress > 0.0) ? 0.0 : settled;
        int boilIdx = stepFrame / 2;
        double boilY = (Math.Sin(stepTime * 2.2) * (3.0 / 720.0 * h) + (Hash2(boilIdx, 301) - 0.5) * (1.4 / 720.0 * h)) * boilWeight;
        double boilRotDeg = (Hash2(boilIdx, 302) - 0.5) * (0.016 * 180.0 / Math.PI) * boilWeight;

        // Final ¡PUM! settle snap right before auto-pause!
        double pumScale = 1.0;
        if (pumProgress > 0.001 && pumProgress < 0.999)
        {
            // Stepped crisp 3-beat stop-motion ¡PUM! stamp (pops up cleanly then locks 1.00!)
            double qPum = Math.Floor(pumProgress * 4.0) / 4.0;
            pumScale = 1.0 + Math.Sin(qPum * Math.PI) * 0.048;
        }

        // Sizes: pops in big (286px) -> spins 3x big -> quick anticipation -> ¡PAM! locks to 196px!
        double startH = 80.0 / 720.0 * h;
        double bigH = 286.0 / 720.0 * h;
        double finalH = (showText ? 196.0 : 232.0) / 720.0 * h;
        double logoH = Lerp(startH, bigH, entryEase);
        logoH *= (1.0 + anticipation * 0.14);
        logoH = Lerp(logoH, finalH, anchorEase) * pumScale;

        double midY = h * 0.485;
        double finalY = showText ? h * 0.315 : h * 0.46;
        double logoX = w * 0.5 + camX;
        double logoY = Lerp(h * 0.54, midY, EaseOutCubic(entryRaw));
        logoY = Lerp(logoY, finalY, anchorEase) + camY + boilY;

        double bgReveal = SmoothStepRange(0.56, 0.62, p);
        double bgScale = Lerp(1.10, 1.0, EaseOutCubic(SmoothStepRange(0.56, 0.74, p)));

        double textRev = EaseOutCubic(SmoothStepRange(0.64, 0.78, p));
        double localRev = EaseOutCubic(SmoothStepRange(0.72, 0.86, p));

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            // ---- LAYER 1: HANDCRAFTED STOP-MOTION COLLAGE BACKGROUND (ONLY REVEALS AT ¡PAM!) ----
            if (bgReveal > 0.004)
            {
                DrawStopMotionCollage(dc, w, h, pal, stepFrame, stepTime, bgReveal, bgScale, camX, camY, isAutoPaused);
            }

            // ---- LAYER 2: OFFICIAL WHITE SYMBOL (BIG ENTRY -> 3 FAST SPINS -> ¡PAM! ANCHOR) ----
            if (entryOpacity > 0.004)
            {
                DrawStopMotionSymbol(dc, w, h, pal, logoX, logoY, logoH, entryOpacity,
                    spinAngle, isSpinning, flatSpin, boilRotDeg, impactBurst, pumProgress, stepFrame);
            }

            // ---- LAYER 3: OFFICIAL WORDMARK + "BATEY GINEBRA" IN PURE WHITE ADVENT SANS ----
            if (showText && textRev > 0.004)
            {
                if (Math.Abs(pumScale - 1.0) > 0.001)
                {
                    dc.PushTransform(new ScaleTransform(pumScale, pumScale, w * 0.5, h * 0.58));
                    try { DrawChurchTypography(dc, w, h, camX, camY, textRev, localRev, 0.0); }
                    finally { dc.Pop(); }
                }
                else
                {
                    DrawChurchTypography(dc, w, h, camX, camY, textRev, localRev, 0.0);
                }
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    // ==================== DEDICATED STOP-MOTION EXIT (COLLAGE PEELS OUT -> 2 SPINS SIN FONDO -> ¡ZAS!) ====================
    private void RenderStopMotionExit(DrawingContext dc, double w, double h)
    {
        if (_symbol is null) return;

        int stopFps = Math.Clamp(_options.StopMotionFps, 8, 20);
        double durSec = Math.Max(0.4, _options.ExitMilliseconds / 1000.0);
        int totalFrames = Math.Max(8, (int)Math.Round(durSec * stopFps));
        double q = _exitProgress >= 0.999
            ? 1.0
            : Math.Floor(Math.Clamp(_exitProgress, 0.0, 1.0) * totalFrames) / totalFrames;
        if (q >= 0.999) return;

        var pal = _options.StopMotionTheme switch
        {
            "EarthOlive" => EarthOlivePalette,
            "CoralPop" => CoralPopPalette,
            _ => RoyalPaperPalette
        };

        int stepFrame = (int)Math.Floor(_liveTimeSeconds * stopFps);
        double stepTime = stepFrame / (double)stopFps;
        bool flatSpin = string.Equals(_options.StopMotionSpinMode, "Flat", StringComparison.OrdinalIgnoreCase);
        bool showText = _options.ShowChurchText;

        // 1) Typography exits crisply in stepped stop-motion beats (0.00 -> 0.22)
        double localRev = 1.0 - EaseOutCubic(SmoothStepRange(0.00, 0.16, q));
        double textRev = 1.0 - EaseOutCubic(SmoothStepRange(0.04, 0.22, q));

        // 2) Collage peels outward toward corners (0.14 -> 0.52), revealing the new live scene behind!
        double peelT = SmoothStepRange(0.14, 0.52, q);
        double exitPeel = peelT * peelT * peelT; // Crisp stop-motion acceleration off-screen
        double baseAlpha = 1.0 - SmoothStepRange(0.16, 0.42, q);
        double collageVisible = 1.0 - SmoothStepRange(0.44, 0.54, q);

        // Stepped camera nudge right as collage unlatches (0.14 -> 0.26)
        double camX = 0, camY = 0;
        if (q >= 0.12 && q < 0.26)
        {
            double d = 1.0 - Math.Clamp((q - 0.12) / 0.14, 0.0, 1.0);
            camX = (Hash2(stepFrame, 41) - 0.5) * (14.0 / 1280.0 * w) * d;
            camY = (Hash2(stepFrame, 52) - 0.5) * (12.0 / 720.0 * h) * d;
        }

        // 3) Emblem swells back to center sin fondo -> 2 fast spins -> ¡ZAS! pop-shrink exit!
        double swellEase = EaseOutCubic(SmoothStepRange(0.16, 0.42, q));
        double spinT = Math.Clamp((q - 0.28) / 0.50, 0.0, 1.0);
        double spinAngle = EaseInOutSine(spinT) * Math.PI * 4.0; // Exactly 2 snappy spins (720 deg)!
        bool isSpinning = q >= 0.28 && q <= 0.80;

        double popOutAnticipation = SmoothStepRange(0.72, 0.80, q) * (1.0 - SmoothStepRange(0.80, 0.86, q));
        double shrinkEase = EaseInExpo(SmoothStepRange(0.80, 0.96, q));

        double finalH = (showText ? 196.0 : 232.0) / 720.0 * h;
        double bigH = 264.0 / 720.0 * h;
        double logoH = Lerp(finalH, bigH, swellEase);
        logoH *= (1.0 + popOutAnticipation * 0.14);
        logoH = Lerp(logoH, 16.0 / 720.0 * h, shrinkEase);

        double finalY = showText ? h * 0.315 : h * 0.46;
        double midY = h * 0.485;
        double logoX = w * 0.5 + camX;
        double logoY = Lerp(finalY, midY, swellEase) + camY;
        double boilRotDeg = (Hash2(stepFrame / 2, 302) - 0.5) * (0.016 * 180.0 / Math.PI) * (1.0 - shrinkEase);
        double logoOpacity = 1.0 - SmoothStepRange(0.88, 0.98, q);

        // Two handcrafted chalk bursts: initial ¡POP! unlatch (0.04 -> 0.22) and final ¡ZAS! snap (0.80 -> 0.98)
        double burstProgress = 0.0;
        if (q >= 0.04 && q < 0.24)
            burstProgress = Math.Clamp((q - 0.04) / 0.20, 0.0, 1.0);
        else if (q >= 0.80 && q < 0.98)
            burstProgress = Math.Clamp((q - 0.80) / 0.18, 0.0, 1.0);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            // ---- LAYER 1: TORN CARDSTOCK COLLAGE PEELING OUTWARD TO CORNERS ----
            if (collageVisible > 0.004)
            {
                DrawStopMotionCollage(dc, w, h, pal, stepFrame, stepTime,
                    bgReveal: collageVisible, bgScale: 1.0, camX: camX, camY: camY,
                    isAutoPaused: false, baseCardOpacity: baseAlpha, exitPeel: exitPeel);
            }

            // ---- LAYER 2: CHURCH TYPOGRAPHY RETIRING CLEANLY ----
            if (showText && (textRev > 0.004 || localRev > 0.004))
            {
                DrawChurchTypography(dc, w, h, camX, camY, textRev, localRev, 0.0);
            }

            // ---- LAYER 3: WHITE SYMBOL SPINNING 2x SIN FONDO OVER NEW SCENE & SNAPPING OUT ----
            if (logoOpacity > 0.004 || burstProgress > 0.01)
            {
                DrawStopMotionSymbol(dc, w, h, pal, logoX, logoY, Math.Max(4.0, logoH), logoOpacity,
                    spinAngle, isSpinning, flatSpin, boilRotDeg,
                    impactBurst: burstProgress, pumProgress: 0.0, stepFrame: stepFrame);
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private static void DrawStopMotionCollage(DrawingContext dc, double w, double h, StopMotionPalette pal,
        int stepFrame, double stepTime, double bgReveal, double bgScale, double camX, double camY, bool isAutoPaused,
        double baseCardOpacity = 1.0, double exitPeel = 0.0)
    {
        double sx = w / 1280.0;
        double sy = h / 720.0;
        double uScale = Math.Min(sx, sy);

        dc.PushOpacity(bgReveal);
        var tg = new TransformGroup();
        tg.Children.Add(new TranslateTransform(camX, camY));
        tg.Children.Add(new ScaleTransform(bgScale, bgScale, w * 0.5, h * 0.46));
        dc.PushTransform(tg);
        try
        {
            // 1. Matte cardstock base sheet (fades cleanly first during exit so new scene appears behind peeling paper corners!)
            if (baseCardOpacity > 0.004)
            {
                dc.PushOpacity(baseCardOpacity);
                try
                {
                    dc.DrawRectangle(pal.BaseGradient, null, new Rect(-60 * sx, -60 * sy, w + 120 * sx, h + 120 * sy));
                    DrawHalftonePatch(dc, w * 0.16, h * 0.42, 7, 7, 15 * uScale, pal.Halftone, stepFrame, 1, uScale);
                    DrawHalftonePatch(dc, w * 0.84, h * 0.36, 7, 7, 15 * uScale, pal.Halftone, stepFrame, 2, uScale);
                }
                finally { dc.Pop(); }
            }

            // 2. Six layered hand-torn cardstock sheets framing the perimeter (peel outward off corners during exit!)
            double sway1 = Math.Sin(stepTime * 1.1) * 14.0 * sx;
            double sway2 = Math.Cos(stepTime * 0.9) * 16.0 * sx;
            double sway3 = Math.Sin(stepTime * 1.3 + 1.4) * 12.0 * sy;
            double jitterScale = isAutoPaused ? 0.0 : uScale;
            double px = exitPeel * w * 0.46;
            double py = exitPeel * h * 0.38;

            // Top-left teal torn sheet (peels up-left)
            DrawTornPaperLayer(dc, [
                new Point(-60 * sx - px, -60 * sy - py),
                new Point(w * 0.36 + sway1 - px, -60 * sy - py),
                new Point(w * 0.23 + sway2 * 0.6 - px, h * 0.19 + sway3 * 0.5 - py),
                new Point(-60 * sx - px, h * 0.34 + sway1 * 0.5 - py)
            ], pal.Cut1, 11, stepFrame, 4.5 * jitterScale, w, h, uScale);

            // Top-right deep paper corner (peels up-right)
            DrawTornPaperLayer(dc, [
                new Point(w * 0.68 - sway2 + px, -60 * sy - py),
                new Point(w + 60 * sx + px, -60 * sy - py),
                new Point(w + 60 * sx + px, h * 0.30 + sway1 * 0.5 - py),
                new Point(w * 0.80 - sway3 * 0.6 + px, h * 0.16 - sway2 * 0.4 - py)
            ], pal.Cut4, 22, stepFrame, 4.5 * jitterScale, w, h, uScale);

            // Right-edge accent paper wedge (peels right)
            DrawTornPaperLayer(dc, [
                new Point(w + 60 * sx + px * 0.9, h * 0.24 + sway3),
                new Point(w + 60 * sx + px * 0.9, h * 0.72 + sway1),
                new Point(w * 0.89 + sway2 * 0.4 + px * 0.9, h * 0.56 + sway3 * 0.4)
            ], pal.Cut5, 33, stepFrame, 5.0 * jitterScale, w, h, uScale);

            // Bottom-left lower fold (peels down-left)
            DrawTornPaperLayer(dc, [
                new Point(-60 * sx - px, h * 0.56 + sway2 * 0.5 + py),
                new Point(w * 0.20 + sway1 * 0.6 - px, h * 0.72 + sway3 * 0.5 + py),
                new Point(w * 0.42 + sway2 - px, h + 60 * sy + py),
                new Point(-60 * sx - px, h + 60 * sy + py)
            ], pal.Cut6, 44, stepFrame, 4.5 * jitterScale, w, h, uScale);

            // Bottom-left warm terracotta torn corner (peels down-left)
            DrawTornPaperLayer(dc, [
                new Point(-60 * sx - px * 1.08, h * 0.74 - sway1 * 0.4 + py * 1.08),
                new Point(w * 0.16 + sway3 * 0.5 - px * 1.08, h * 0.78 + sway2 * 0.4 + py * 1.08),
                new Point(w * 0.28 + sway1 * 0.6 - px * 1.08, h + 60 * sy + py * 1.08),
                new Point(-60 * sx - px * 1.08, h + 60 * sy + py * 1.08)
            ], pal.Cut2, 55, stepFrame, 5.2 * jitterScale, w, h, uScale);

            // Bottom-right golden ochre torn corner (peels down-right)
            DrawTornPaperLayer(dc, [
                new Point(w * 0.68 - sway1 * 0.5 + px, h + 60 * sy + py),
                new Point(w * 0.82 - sway3 * 0.5 + px, h * 0.74 - sway2 * 0.4 + py),
                new Point(w + 60 * sx + px, h * 0.58 + sway1 * 0.5 + py),
                new Point(w + 60 * sx + px, h + 60 * sy + py)
            ], pal.Cut3, 66, stepFrame, 5.2 * jitterScale, w, h, uScale);

            // Translucent masking/washi tape strips riding off with their corners!
            DrawWashiTapeStrip(dc, w * 0.20 - px, h * 0.15 - py, 92 * uScale, 24 * uScale, -33.2, pal.Tape, stepFrame, 71, uScale);
            DrawWashiTapeStrip(dc, w * 0.81 + px, h * 0.76 + py, 98 * uScale, 24 * uScale, -29.8, pal.Tape, stepFrame, 72, uScale);
            DrawWashiTapeStrip(dc, w * 0.14 - px, h * 0.78 + py, 84 * uScale, 22 * uScale,  30.9, pal.Tape, stepFrame, 73, uScale);

            // 3. Hand-drawn stop-motion chalk waves, popping starbursts & cut paper stars scatter outward!
            DrawChalkWaveLine(dc, w * 0.04 - px * 0.8, h * 0.44, w * 0.20 - px * 0.8, h * 0.38, pal.ChalkColor, stepFrame, 1, uScale);
            DrawChalkWaveLine(dc, w * 0.80 + px * 0.8, h * 0.48, w * 0.96 + px * 0.8, h * 0.42, pal.ChalkColor, stepFrame, 2, uScale);

            DrawChalkBurst(dc, w * 0.14 - px * 0.8, h * 0.28 - py * 0.6, 24 * uScale, pal.ChalkColor, stepFrame, 3, uScale);
            DrawChalkBurst(dc, w * 0.87 + px * 0.8, h * 0.24 - py * 0.6, 22 * uScale, pal.AccentColor, stepFrame, 7, uScale);
            DrawChalkBurst(dc, w * 0.88 + px * 0.8, h * 0.82 + py * 0.6, 24 * uScale, pal.ChalkColor, stepFrame, 11, uScale);
            DrawChalkBurst(dc, w * 0.12 - px * 0.8, h * 0.84 + py * 0.6, 20 * uScale, pal.AccentColor, stepFrame, 15, uScale);

            (double X, double Y, double R, Color Col)[] stars =
            [
                (0.24, 0.11, 13, pal.AccentColor),
                (0.77, 0.12, 11, pal.ChalkColor),
                (0.10, 0.54, 10, pal.Accent2Color),
                (0.91, 0.52, 12, pal.AccentColor),
                (0.28, 0.88, 11, pal.ChalkColor),
                (0.73, 0.87, 13, pal.Accent2Color),
                (0.06, 0.20, 9,  pal.ChalkColor),
                (0.93, 0.70, 10, pal.ChalkColor)
            ];
            for (int i = 0; i < stars.Length; i++)
            {
                var st = stars[i];
                double dx = Math.Sin(stepTime * 0.8 + i * 1.7) * 8.0 * sx + (st.X < 0.5 ? -px * 0.7 : px * 0.7);
                double dy = Math.Cos(stepTime * 0.9 + i * 2.1) * 7.0 * sy + (st.Y < 0.5 ? -py * 0.7 : py * 0.7);
                DrawCutoutStar(dc, w * st.X + dx, h * st.Y + dy, st.R * uScale, st.Col, stepFrame, i + 1, uScale);
            }

            if (baseCardOpacity > 0.004)
            {
                dc.PushOpacity(baseCardOpacity);
                try
                {
                    // Warm center paper spotlight for crisp broadcast legibility
                    dc.DrawRectangle(CenterPaperSpotlight, null, new Rect(-60 * sx, -60 * sy, w + 120 * sx, h + 120 * sy));

                    // 4. REAL 12 FPS FIBROUS CARDSTOCK PAPER BOIL OVERLAY!
                    var grainBrushes = PaperGrainBrushes.Value;
                    var grain = grainBrushes[Math.Abs(stepFrame) & 3];
                    int ox = (int)(Hash2(stepFrame, 991) * 128.0);
                    int oy = (int)(Hash2(stepFrame, 997) * 128.0);
                    dc.PushTransform(new TranslateTransform(ox, oy));
                    dc.DrawRectangle(grain, null, new Rect(-ox - 60 * sx, -oy - 60 * sy, w + 240 * sx, h + 240 * sy));
                    dc.Pop();
                }
                finally { dc.Pop(); }
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private void DrawStopMotionSymbol(DrawingContext dc, double w, double h, StopMotionPalette pal,
        double logoX, double logoY, double logoH, double entryOpacity,
        double spinAngle, bool isSpinning, bool flatSpin, double boilRotDeg,
        double impactBurst, double pumProgress, int stepFrame)
    {
        if (_symbol is null) return;
        double uScale = Math.Min(w / 1280.0, h / 720.0);
        double symAspect = _symbol.PixelWidth / Math.Max(1.0, (double)_symbol.PixelHeight);
        double symW = logoH * symAspect;
        double symH = logoH;

        // 1. Handcrafted stop-motion radial chalk ticks on ¡PAM! anchor OR final ¡PUM! pause snap!
        double burstT = (impactBurst > 0.01 && impactBurst < 0.92)
            ? impactBurst
            : (pumProgress > 0.02 && pumProgress < 0.95 ? pumProgress : -1.0);
        if (burstT >= 0.0)
        {
            bool isFinalPum = impactBurst <= 0.01 || impactBurst >= 0.92;
            double r0 = (isFinalPum ? 76.0 : 96.0) * uScale + burstT * (isFinalPum ? 62.0 : 95.0) * uScale;
            double r1 = r0 + (1.0 - burstT) * (isFinalPum ? 28.0 : 44.0) * uScale;
            double alpha = Math.Pow(1.0 - burstT, 1.2) * (isFinalPum ? 0.62 : 0.92);
            var pen = new Pen(FreezeBrush(Color.FromArgb((byte)Math.Clamp((int)Math.Round(alpha * 255), 0, 255),
                pal.ImpactColor.R, pal.ImpactColor.G, pal.ImpactColor.B)),
                Math.Max(1.8, (1.0 - burstT) * (isFinalPum ? 4.8 : 6.5) * uScale))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();

            const int rays = 10;
            for (int i = 0; i < rays; i++)
            {
                double a = (i / (double)rays) * Math.PI * 2.0 + 0.18 + (Hash2(i, stepFrame) - 0.5) * 0.08;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                dc.DrawLine(pen,
                    new Point(logoX + ca * r0 * 1.12, logoY + sa * r0 * 0.92),
                    new Point(logoX + ca * r1 * 1.12, logoY + sa * r1 * 0.92));
            }
        }

        // 2. Symbol transform (3D Y-axis coin spin OR flat Z-axis spin)
        dc.PushOpacity(entryOpacity);
        dc.PushTransform(new TranslateTransform(logoX, logoY));
        try
        {
            var localRect = new Rect(-symW * 0.5, -symH * 0.5, symW, symH);

            if (!flatSpin)
            {
                double cosA = Math.Cos(spinAngle);
                double sinA = Math.Sin(spinAngle);
                double sx = (cosA >= 0 ? 1.0 : -1.0) * Math.Max(0.10, Math.Abs(cosA));
                double tiltDeg = sinA * (0.09 * 180.0 / Math.PI) * (isSpinning ? 1.0 : 0.0);

                dc.PushTransform(new RotateTransform(boilRotDeg + tiltDeg));
                try
                {
                    // Tactile stop-motion smear echo during rapid 3D spin
                    if (isSpinning && Math.Abs(sinA) > 0.25)
                    {
                        dc.PushOpacity(0.24);
                        dc.PushTransform(new ScaleTransform(sx * 1.08, 1.0));
                        var echoRect = localRect;
                        echoRect.Offset(-sinA * 10.0 * uScale, 0);
                        dc.DrawImage(_symbol, echoRect);
                        dc.Pop();
                        dc.Pop();
                    }

                    dc.PushTransform(new ScaleTransform(sx, 1.0));
                    try
                    {
                        DrawSymbolWithCutoutShadow(dc, localRect, uScale);
                    }
                    finally { dc.Pop(); }
                }
                finally { dc.Pop(); }
            }
            else
            {
                double angleDeg = spinAngle * 180.0 / Math.PI;
                if (isSpinning)
                {
                    dc.PushOpacity(0.22);
                    dc.PushTransform(new RotateTransform(angleDeg - 12.6));
                    dc.DrawImage(_symbol, localRect);
                    dc.Pop();
                    dc.Pop();
                }

                dc.PushTransform(new RotateTransform(angleDeg + boilRotDeg));
                try
                {
                    DrawSymbolWithCutoutShadow(dc, localRect, uScale);
                }
                finally { dc.Pop(); }
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private void DrawSymbolWithCutoutShadow(DrawingContext dc, Rect localRect, double uScale)
    {
        if (_cachedShadow is not null)
        {
            var shRect = ExpandForPadding(localRect, _shadowPadX, _shadowPadY);
            shRect.Offset(3.0 * uScale, 6.0 * uScale);
            dc.PushOpacity(0.54);
            dc.DrawImage(_cachedShadow, shRect);
            dc.Pop();
        }
        dc.DrawImage(_symbol!, localRect);
    }

    // ==================== STOP-MOTION PAPER & DOODLE PRIMITIVES ====================
    private static void DrawTornPaperLayer(DrawingContext dc, Point[] points, Brush fillBrush,
        int seed, int stepFrame, double jitterPx, double w, double h, double uScale)
    {
        double jx = (Hash2(seed, stepFrame * 3 + 1) - 0.5) * jitterPx;
        double jy = (Hash2(seed, stepFrame * 3 + 2) - 0.5) * jitterPx;
        double jRotDeg = jitterPx > 0.01 ? (Hash2(seed, stepFrame * 3 + 3) - 0.5) * (0.014 * 180.0 / Math.PI) : 0.0;

        double cx = 0, cy = 0;
        for (int i = 0; i < points.Length; i++) { cx += points[i].X; cy += points[i].Y; }
        cx /= points.Length; cy /= points.Length;

        var rough = new System.Collections.Generic.List<Point>(48);
        int boilIdx = (stepFrame / 3) % 3;
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            int segs = Math.Clamp((int)(dist / Math.Max(10.0, 26.0 * uScale)), 2, 22);
            double nx = -dy / Math.Max(1.0, dist);
            double ny = dx / Math.Max(1.0, dist);
            bool isOuter = (a.X < -10 * uScale && b.X < -10 * uScale)
                        || (a.X > w + 10 * uScale && b.X > w + 10 * uScale)
                        || (a.Y < -10 * uScale && b.Y < -10 * uScale)
                        || (a.Y > h + 10 * uScale && b.Y > h + 10 * uScale);
            rough.Add(a);
            if (!isOuter)
            {
                for (int s = 1; s < segs; s++)
                {
                    double u = s / (double)segs;
                    double jag = (Hash2(seed * 97 + i * 31 + s, boilIdx * 7) - 0.5) * 11.5 * uScale;
                    rough.Add(new Point(a.X + dx * u + nx * jag, a.Y + dy * u + ny * jag));
                }
            }
        }

        var geom = BuildClosedPolygon(rough);
        var tg = new TransformGroup();
        tg.Children.Add(new RotateTransform(jRotDeg, cx, cy));
        tg.Children.Add(new TranslateTransform(jx, jy));
        dc.PushTransform(tg);
        try
        {
            // Soft tabletop multi-pass shadow
            dc.PushTransform(new TranslateTransform(6.0 * uScale, 11.0 * uScale));
            dc.DrawGeometry(PaperShadowFar, null, geom);
            dc.Pop();

            dc.PushTransform(new TranslateTransform(3.5 * uScale, 6.5 * uScale));
            dc.DrawGeometry(PaperShadowNear, null, geom);
            dc.Pop();

            // Authentic white torn-fiber inner deckle rim
            dc.PushTransform(new TranslateTransform(-2.2 * uScale, -2.2 * uScale));
            dc.DrawGeometry(PaperDeckleRim, null, geom);
            dc.Pop();

            // Colored matte cardstock sheet + delicate highlight bevel
            dc.DrawGeometry(fillBrush, PaperBevelPen, geom);
        }
        finally
        {
            dc.Pop();
        }
    }

    private static StreamGeometry BuildClosedPolygon(System.Collections.Generic.IReadOnlyList<Point> pts)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(pts[0], isFilled: true, isClosed: true);
            for (int i = 1; i < pts.Count; i++)
                ctx.LineTo(pts[i], isStroked: true, isSmoothJoin: false);
        }
        g.Freeze();
        return g;
    }

    private static void DrawHalftonePatch(DrawingContext dc, double cx, double cy, int cols, int rows,
        double spacing, Brush brush, int stepFrame, int seed, double uScale)
    {
        double rotDeg = ((Hash2(seed, stepFrame / 4) - 0.5) * 0.08 - 0.22) * (180.0 / Math.PI);
        dc.PushTransform(new TranslateTransform(cx, cy));
        dc.PushTransform(new RotateTransform(rotDeg));
        try
        {
            double maxDist = cols * spacing * 0.65;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    double px = (c - (cols - 1) * 0.5) * spacing;
                    double py = (r - (rows - 1) * 0.5) * spacing;
                    double dist = Math.Sqrt(px * px + py * py) / Math.Max(1.0, maxDist);
                    if (dist > 1.05) continue;
                    double rad = Math.Max(0.8 * uScale, (1.0 - dist * 0.72) * 3.1 * uScale);
                    dc.DrawEllipse(brush, null, new Point(px, py), rad, rad);
                }
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawCutoutStar(DrawingContext dc, double x, double y, double r, Color color,
        int stepFrame, int seed, double uScale)
    {
        int boil = stepFrame / 2;
        double angleDeg = (boil * 0.22 * ((seed & 1) == 0 ? 1 : -1) + Hash1(seed * 17) * Math.PI) * (180.0 / Math.PI);
        double sc = 0.88 + 0.22 * (((boil + seed) % 3 == 0) ? 1.0 : 0.4);

        var pts = new Point[8];
        for (int i = 0; i < 8; i++)
        {
            double rr = (i & 1) == 0 ? r : r * 0.36;
            double a = i * Math.PI / 4.0;
            pts[i] = new Point(Math.Cos(a) * rr, Math.Sin(a) * rr);
        }
        var starGeom = BuildClosedPolygon(pts);
        var fill = FreezeBrush(color);

        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new RotateTransform(angleDeg));
        dc.PushTransform(new ScaleTransform(sc, sc));
        try
        {
            dc.PushTransform(new TranslateTransform(0, 3.0 * uScale));
            dc.DrawGeometry(StarShadowBrush, null, starGeom);
            dc.Pop();
            dc.DrawGeometry(fill, null, starGeom);
        }
        finally
        {
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawChalkBurst(DrawingContext dc, double x, double y, double r, Color color,
        int stepFrame, int seed, double uScale)
    {
        int cycle = ((stepFrame / 3) + seed * 5) % 9;
        if (cycle > 5) return;
        double grow = cycle < 2 ? 0.65 : (cycle < 4 ? 1.0 : 0.8);
        double rotDeg = (cycle * 0.14 + seed) * (180.0 / Math.PI);
        var pen = FreezePen(Color.FromArgb(158, color.R, color.G, color.B), Math.Max(1.4, 2.6 * uScale));

        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new RotateTransform(rotDeg));
        try
        {
            const int count = 7;
            for (int i = 0; i < count; i++)
            {
                double a = (i / (double)count) * Math.PI * 2.0 + (Hash2(i, cycle + seed) - 0.5) * 0.12;
                double r0 = r * 0.48 * grow;
                double r1 = r * (0.95 + Hash2(i + 11, cycle) * 0.25) * grow;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                dc.DrawLine(pen, new Point(ca * r0, sa * r0), new Point(ca * r1, sa * r1));
            }
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawWashiTapeStrip(DrawingContext dc, double x, double y, double tw, double th,
        double angleDeg, Brush tapeBrush, int stepFrame, int seed, double uScale)
    {
        double j = (Hash2(seed, stepFrame / 3) - 0.5) * 2.5 * uScale;
        double notch = 5.0 * uScale;
        double skew = 2.0 * uScale;
        var geom = BuildClosedPolygon([
            new Point(-tw * 0.5, -th * 0.5),
            new Point( tw * 0.5, -th * 0.5 + skew),
            new Point( tw * 0.5 - notch, 0),
            new Point( tw * 0.5,  th * 0.5),
            new Point(-tw * 0.5,  th * 0.5 - skew),
            new Point(-tw * 0.5 + notch, 0)
        ]);

        dc.PushTransform(new TranslateTransform(x + j, y));
        dc.PushTransform(new RotateTransform(angleDeg));
        try
        {
            dc.DrawGeometry(tapeBrush, null, geom);
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawChalkWaveLine(DrawingContext dc, double x0, double y0, double x1, double y1,
        Color color, int stepFrame, int seed, double uScale)
    {
        int boil = stepFrame / 2;
        double thickness = Math.Max(1.4, 2.6 * uScale);
        var pen = new Pen(FreezeBrush(Color.FromArgb(88, color.R, color.G, color.B)), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            DashCap = PenLineCap.Round,
            DashStyle = new DashStyle([4.6, 3.85], -(boil * 2.6))
        };
        pen.Freeze();

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            const int steps = 18;
            for (int i = 0; i <= steps; i++)
            {
                double u = i / (double)steps;
                double px = Lerp(x0, x1, u);
                double py = Lerp(y0, y1, u) + Math.Sin(u * Math.PI * 3.0 + boil * 0.55 + seed) * 14.0 * uScale;
                var pt = new Point(px, py);
                if (i == 0) ctx.BeginFigure(pt, isFilled: false, isClosed: false);
                else ctx.LineTo(pt, isStroked: true, isSmoothJoin: true);
            }
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    private static double Hash2(int a, int b) => Hash1(a * 73.17 + b * 191.31);

    private static double EaseOutBack(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        const double c1 = 1.45;
        const double c3 = c1 + 1.0;
        return 1.0 + c3 * Math.Pow(t - 1.0, 3.0) + c1 * Math.Pow(t - 1.0, 2.0);
    }

    private static double EaseInOutSine(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return -(Math.Cos(Math.PI * t) - 1.0) * 0.5;
    }
}
