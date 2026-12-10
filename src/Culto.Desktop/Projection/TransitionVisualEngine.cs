using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Culto.Core;

namespace Culto.Desktop.Projection;

/// <summary>
/// Deterministic 60 FPS transition compositor used by live timed blends,
/// live T-Bar manual transitions, and the interactive transition editor scrubber.
/// </summary>
internal sealed partial class TransitionVisualEngine : IDisposable
{
    public Grid OverlayRoot { get; } = new() { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };

    private readonly Border _colorFadeOverlay = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Grid _lightLeakOverlay = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false, ClipToBounds = true };
    private readonly Border _lightLeakVeil = new();
    private readonly Rectangle _lightLeakBeam = new();
    private readonly Ellipse _lightLeakFlare = new();
    private readonly Grid _splitOverlay = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false, ClipToBounds = true };
    private readonly Border _splitFirst = new() { ClipToBounds = true };
    private readonly Border _splitSecond = new() { ClipToBounds = true };
    private readonly Rectangle _splitFirstRect = new();
    private readonly Rectangle _splitSecondRect = new();

    private WriteableBitmap? _lumaBitmap;
    private byte[]? _lumaPixels;
    private int _lumaWidth, _lumaHeight;
    private ImageBrush? _lumaBrush;
    private readonly byte[] _lumaLut = new byte[256];

    private BlurEffect? _outgoingBlur;
    private BlurEffect? _incomingBlur;
    private FrameworkElement? _lastOutgoing;
    private FrameworkElement? _lastIncoming;

    public TransitionVisualEngine()
    {
        BuildLightLeakVisuals();
        BuildSplitVisuals();
        OverlayRoot.Children.Add(_splitOverlay);
        OverlayRoot.Children.Add(_lightLeakOverlay);
        OverlayRoot.Children.Add(_colorFadeOverlay);
        Initialize3DVisuals();
        InitializeStingerVisuals();
        InitializeStopMotionVisuals();
    }

    public static double EaseInOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    }

    public static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void Apply(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height,
        TransitionOptions options, string? logoPath = null)
    {
        progress = Math.Clamp(progress, 0, 1);
        if (width < 1 || height < 1) return;
        _lastOutgoing = outgoing;
        _lastIncoming = incoming;
        var opt = options.Normalize();

        HideUnusedOverlays(opt.Kind);
        ClearTransientEffects(outgoing, incoming, opt.Kind);

        switch (opt.Kind)
        {
            case "Cut":
                outgoing.Opacity = progress >= 1 ? 0 : 1;
                incoming.Opacity = 1;
                outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;
                break;

            case "Dissolve":
                outgoing.Opacity = 1 - progress;
                incoming.Opacity = 1;
                outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;
                break;

            case "Slide":
                ApplySlide(outgoing, incoming, progress, width, height, opt.Direction);
                break;

            case "Swipe":
                ApplySwipe(outgoing, incoming, progress, opt.Direction, opt.SwipeMode);
                break;

            case "Zoom":
                ApplyZoom(outgoing, incoming, progress);
                break;

            case "FadeToColor":
                ApplyFadeToColor(outgoing, incoming, progress, opt.ColorFade);
                break;

            case "LumaWipe":
                ApplyLumaWipe(outgoing, incoming, progress, opt.Luma);
                break;

            case "Blur":
                ApplyBlur(outgoing, incoming, progress, width, height, opt.Blur, opt.Direction);
                break;

            case "LightLeak":
                ApplyLightLeak(outgoing, incoming, progress, width, height, opt.LightLeak);
                break;

            case "Cube3D":
                Apply3D(outgoing, incoming, progress, width, height, opt.ThreeD, opt.Direction);
                break;

            case "Split":
                ApplySplit(outgoing, incoming, progress, width, height, opt.Split);
                break;

            case "Stinger":
                ApplyStinger(outgoing, incoming, progress, width, height, opt.Stinger, logoPath);
                break;

            case "StopMotionLogos":
                ApplyStopMotionLogos(outgoing, incoming, progress, width, height, opt, logoPath);
                break;

            default:
                outgoing.Opacity = 1 - progress;
                incoming.Opacity = 1;
                break;
        }
    }

    public void Reset(FrameworkElement? outgoing = null, FrameworkElement? incoming = null)
    {
        var outEl = outgoing ?? _lastOutgoing;
        var inEl = incoming ?? _lastIncoming;
        if (outEl is not null)
        {
            outEl.Opacity = 1;
            outEl.OpacityMask = null;
            outEl.Effect = null;
            outEl.Clip = null;
            outEl.RenderTransform = Transform.Identity;
            outEl.RenderTransformOrigin = new Point();
        }
        if (inEl is not null)
        {
            inEl.Opacity = 1;
            inEl.OpacityMask = null;
            inEl.Effect = null;
            inEl.Clip = null;
            inEl.RenderTransform = Transform.Identity;
            inEl.RenderTransformOrigin = new Point();
        }
        HideAllOverlays();
        StopStingerVideo();
        _lastOutgoing = null;
        _lastIncoming = null;
    }

    private static readonly SolidColorBrush SplitSeamBrush = CreateFrozenBrush(Color.FromArgb(140, 0, 0, 0));
    private FrameworkElement? _cachedSplitTarget;
    private bool _cachedSplitHorizontal;

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private void HideAllOverlays()
    {
        OverlayRoot.Visibility = Visibility.Collapsed;
        _colorFadeOverlay.Visibility = Visibility.Collapsed;
        _lightLeakOverlay.Visibility = Visibility.Collapsed;
        _splitOverlay.Visibility = Visibility.Collapsed;
        _splitFirstRect.Fill = null;
        _splitSecondRect.Fill = null;
        _cachedSplitTarget = null;
        Hide3DOverlay();
        HideStingerOverlay();
        HideStopMotionOverlay();
    }

    private void HideUnusedOverlays(string kind)
    {
        bool needsOverlay = kind is "FadeToColor" or "LightLeak" or "Cube3D" or "Split" or "Stinger" or "StopMotionLogos";
        OverlayRoot.Visibility = needsOverlay ? Visibility.Visible : Visibility.Collapsed;
        if (kind != "FadeToColor") _colorFadeOverlay.Visibility = Visibility.Collapsed;
        if (kind != "LightLeak") _lightLeakOverlay.Visibility = Visibility.Collapsed;
        if (kind != "Split") _splitOverlay.Visibility = Visibility.Collapsed;
        if (kind != "Cube3D") Hide3DOverlay();
        if (kind != "Stinger") { HideStingerOverlay(); StopStingerVideo(); }
        if (kind != "StopMotionLogos") HideStopMotionOverlay();
    }

    private static void ClearTransientEffects(FrameworkElement outgoing, FrameworkElement incoming, string kind)
    {
        if (kind is not ("LumaWipe" or "Swipe"))
        {
            if (outgoing.OpacityMask is not null) outgoing.OpacityMask = null;
            if (incoming.OpacityMask is not null) incoming.OpacityMask = null;
        }
        if (kind != "Blur")
        {
            if (outgoing.Effect is not null) outgoing.Effect = null;
            if (incoming.Effect is not null) incoming.Effect = null;
        }
    }

    private static void ApplyScaleTransform(FrameworkElement element, double scaleX, double scaleY)
    {
        if (element.RenderTransform is ScaleTransform existing && !existing.IsFrozen)
        {
            existing.ScaleX = scaleX;
            existing.ScaleY = scaleY;
            return;
        }
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.RenderTransform = new ScaleTransform(scaleX, scaleY);
    }

    private static void ApplyTranslateTransform(FrameworkElement element, double x, double y)
    {
        if (element.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
        {
            existing.X = x;
            existing.Y = y;
            return;
        }
        element.RenderTransform = new TranslateTransform(x, y);
    }

    private static void ApplySlide(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height, string direction)
    {
        var eased = EaseInOutCubic(progress);
        outgoing.Opacity = 1;
        incoming.Opacity = 1;
        var (dx, dy) = direction switch
        {
            "Right" => (width, 0.0),
            "Up" => (0.0, -height),
            "Down" => (0.0, height),
            _ => (-width, 0.0)
        };
        ApplyTranslateTransform(outgoing, dx * eased, dy * eased);
        ApplyTranslateTransform(incoming, -dx * (1 - eased), -dy * (1 - eased));
    }

    private static void ApplySwipe(FrameworkElement outgoing, FrameworkElement incoming, double progress, string direction, string swipeMode)
    {
        var eased = EaseInOutCubic(progress);
        outgoing.Opacity = 1;
        incoming.Opacity = 1;
        outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;

        // Soft 4% feathered linear gradient mask on outgoing reveals incoming smoothly at 60 FPS.
        const double feather = 0.04;
        var edge = eased * (1 + feather) - feather;
        var start = Math.Clamp(edge, 0, 1);
        var end = Math.Clamp(edge + feather, 0, 1);
        var dir = swipeMode == "Out" ? InvertDirection(direction) : direction;
        var (p0, p1) = dir switch
        {
            "Right" => (new Point(0, 0.5), new Point(1, 0.5)),
            "Up" => (new Point(0.5, 1), new Point(0.5, 0)),
            "Down" => (new Point(0.5, 0), new Point(0.5, 1)),
            _ => (new Point(1, 0.5), new Point(0, 0.5))
        };

        var mask = new LinearGradientBrush { StartPoint = p0, EndPoint = p1 };
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), start));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), end));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 1));
        mask.Freeze();
        outgoing.OpacityMask = mask;
    }

    private static string InvertDirection(string direction) => direction switch
    {
        "Left" => "Right",
        "Right" => "Left",
        "Up" => "Down",
        "Down" => "Up",
        _ => "Right"
    };

    private static void ApplyZoom(FrameworkElement outgoing, FrameworkElement incoming, double progress)
    {
        var eased = SmoothStep(progress);
        outgoing.Opacity = 1 - progress;
        incoming.Opacity = 1;
        ApplyScaleTransform(outgoing, 1 + 0.12 * eased, 1 + 0.12 * eased);
        ApplyScaleTransform(incoming, 0.88 + 0.12 * eased, 0.88 + 0.12 * eased);
    }

    private void ApplyFadeToColor(FrameworkElement outgoing, FrameworkElement incoming, double progress, FadeToColorOptions options)
    {
        var peak = options.PeakPoint;
        var color = ParseColor(options.Color, Colors.Black);
        if (_colorFadeOverlay.Background is not SolidColorBrush existing || existing.Color != color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            _colorFadeOverlay.Background = brush;
        }
        _colorFadeOverlay.Visibility = Visibility.Visible;
        incoming.Opacity = 1;
        outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;

        if (progress <= peak)
        {
            outgoing.Opacity = 1;
            _colorFadeOverlay.Opacity = SmoothStep(progress / Math.Max(0.01, peak));
        }
        else
        {
            outgoing.Opacity = 0;
            _colorFadeOverlay.Opacity = SmoothStep(1 - (progress - peak) / Math.Max(0.01, 1 - peak));
        }
    }

    private void ApplyLumaWipe(FrameworkElement outgoing, FrameworkElement incoming, double progress, LumaWipeOptions options)
    {
        incoming.Opacity = 1;
        outgoing.Opacity = 1;
        outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;

        if (progress <= 0.0005) { outgoing.OpacityMask = null; return; }
        if (progress >= 0.9995) { outgoing.Opacity = 0; outgoing.OpacityMask = null; return; }

        var mask = LumaMaskCatalog.GetMaskData(options.MaskId, options.CustomMaskPath);
        if (_lumaBitmap is null || _lumaWidth != mask.Width || _lumaHeight != mask.Height)
        {
            _lumaWidth = mask.Width;
            _lumaHeight = mask.Height;
            _lumaBitmap = new WriteableBitmap(_lumaWidth, _lumaHeight, 96, 96, PixelFormats.Bgra32, null);
            _lumaPixels = new byte[_lumaWidth * _lumaHeight * 4];
            _lumaBrush = new ImageBrush(_lumaBitmap) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(_lumaBrush, BitmapScalingMode.Linear);
        }

        double soft = Math.Max(0.004, options.Softness);
        double threshold = progress * (1.0 + soft) - soft;
        bool invert = options.Invert;
        for (int i = 0; i < 256; i++)
        {
            double luma = invert ? (1.0 - i / 255.0) : (i / 255.0);
            double a = Math.Clamp((luma - threshold) / soft, 0.0, 1.0);
            _lumaLut[i] = (byte)Math.Round(a * 255.0);
        }

        UpdateLumaBitmap(_lumaBitmap, _lumaPixels!, mask.Luma, _lumaWidth, _lumaHeight, _lumaLut);
        if (!ReferenceEquals(outgoing.OpacityMask, _lumaBrush))
            outgoing.OpacityMask = _lumaBrush;
    }

    private static void UpdateLumaBitmap(WriteableBitmap bitmap, byte[] buffer, byte[] src, int width, int height, byte[] lut)
    {
        var dst = MemoryMarshal.Cast<byte, uint>(buffer.AsSpan());
        int count = Math.Min(src.Length, dst.Length);
        for (int i = 0; i < count; i++)
            dst[i] = (uint)lut[src[i]] << 24;
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), buffer, width * 4, 0);
    }

    private void ApplyBlur(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height,
        BlurTransitionOptions options, string direction)
    {
        var intensity = options.Intensity / 100.0;
        var scaleFactor = Math.Clamp(width / 1280.0, 0.5, 1.4);
        var bell = Math.Sin(progress * Math.PI);

        if (progress <= 0.001 || progress >= 0.999)
        {
            outgoing.Effect = incoming.Effect = null;
            outgoing.Opacity = progress >= 0.999 ? 0 : 1;
            incoming.Opacity = 1;
            outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;
            return;
        }

        _outgoingBlur ??= new BlurEffect { RenderingBias = RenderingBias.Performance };
        _incomingBlur ??= new BlurEffect { RenderingBias = RenderingBias.Performance };

        if (options.Style == "Whip")
        {
            // Fast whip-pan acceleration peaking sharply at the midpoint.
            var eased = progress < 0.5
                ? 0.5 * Math.Pow(2 * progress, 3.2)
                : 1 - 0.5 * Math.Pow(2 * (1 - progress), 3.2);
            var radius = Math.Pow(bell, 1.4) * 44.0 * intensity * scaleFactor;
            _outgoingBlur.Radius = radius;
            _incomingBlur.Radius = radius;
            outgoing.Effect = _outgoingBlur;
            incoming.Effect = _incomingBlur;

            var (dx, dy) = direction switch
            {
                "Right" => (width, 0.0),
                "Up" => (0.0, -height),
                "Down" => (0.0, height),
                _ => (-width, 0.0)
            };
            bool horiz = direction is "Left" or "Right";
            double stretch = 1.0 + 0.08 * intensity * bell;
            outgoing.RenderTransformOrigin = incoming.RenderTransformOrigin = new Point(0.5, 0.5);
            outgoing.RenderTransform = new TransformGroup
            {
                Children = { new ScaleTransform(horiz ? stretch : 1, horiz ? 1 : stretch), new TranslateTransform(dx * eased, dy * eased) }
            };
            incoming.RenderTransform = new TransformGroup
            {
                Children = { new ScaleTransform(horiz ? stretch : 1, horiz ? 1 : stretch), new TranslateTransform(-dx * (1 - eased), -dy * (1 - eased)) }
            };
            outgoing.Opacity = 1;
            incoming.Opacity = 1;
        }
        else
        {
            // Cinema Rack Focus: outgoing blurs out while incoming pulls sharply into focus.
            var maxRadius = 32.0 * intensity * scaleFactor;
            var outRadius = Math.Clamp(progress * 1.4, 0, 1) * maxRadius;
            var inRadius = Math.Clamp((1 - progress) * 1.4, 0, 1) * maxRadius;
            if (outRadius > 0.15)
            {
                _outgoingBlur.Radius = outRadius;
                if (!ReferenceEquals(outgoing.Effect, _outgoingBlur)) outgoing.Effect = _outgoingBlur;
            }
            else if (outgoing.Effect is not null)
            {
                outgoing.Effect = null;
            }
            if (inRadius > 0.15)
            {
                _incomingBlur.Radius = inRadius;
                if (!ReferenceEquals(incoming.Effect, _incomingBlur)) incoming.Effect = _incomingBlur;
            }
            else if (incoming.Effect is not null)
            {
                incoming.Effect = null;
            }
            var eased = SmoothStep(progress);
            outgoing.Opacity = 1 - eased;
            incoming.Opacity = 1;
            var zoomAmt = 0.045 * intensity;
            ApplyScaleTransform(outgoing, 1 + zoomAmt * eased, 1 + zoomAmt * eased);
            ApplyScaleTransform(incoming, 1 + zoomAmt * (1 - eased), 1 + zoomAmt * (1 - eased));
        }
    }

    private void BuildLightLeakVisuals()
    {
        _lightLeakBeam.HorizontalAlignment = HorizontalAlignment.Center;
        _lightLeakBeam.VerticalAlignment = VerticalAlignment.Center;
        _lightLeakFlare.HorizontalAlignment = HorizontalAlignment.Center;
        _lightLeakFlare.VerticalAlignment = VerticalAlignment.Center;
        _lightLeakOverlay.Children.Add(_lightLeakVeil);
        _lightLeakOverlay.Children.Add(_lightLeakBeam);
        _lightLeakOverlay.Children.Add(_lightLeakFlare);
    }

    private void ApplyLightLeak(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height, LightLeakOptions options)
    {
        _lightLeakOverlay.Visibility = Visibility.Visible;
        var baseColor = ParseColor(options.Color, Color.FromRgb(255, 184, 77));
        var brightCore = BlendWithWhite(baseColor, 0.72);
        var intensity = options.Intensity / 100.0;
        var bell = Math.Sin(progress * Math.PI);
        var peak = Math.Pow(bell, 1.35);

        // Crossfade cleanly under the bloom peak with gentle warm optical drift.
        var blendT = SmoothStep(Math.Clamp((progress - 0.18) / 0.64, 0, 1));
        outgoing.Opacity = 1 - blendT;
        incoming.Opacity = 1;
        ApplyScaleTransform(outgoing, 1 + 0.03 * progress, 1 + 0.03 * progress);
        ApplyScaleTransform(incoming, 1.03 - 0.03 * progress, 1.03 - 0.03 * progress);

        // 1. Warm bloom veil
        var veilBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Math.Clamp(peak * 0.58 * intensity, 0, 0.85) * 255),
            brightCore.R, brightCore.G, brightCore.B));
        veilBrush.Freeze();
        _lightLeakVeil.Background = veilBrush;

        // 2. Sweeping angled light beam
        var diag = Math.Sqrt(width * width + height * height);
        _lightLeakBeam.Width = diag * 0.62;
        _lightLeakBeam.Height = diag * 1.4;
        var beamBrush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        beamBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, baseColor.R, baseColor.G, baseColor.B), 0));
        beamBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(185 * intensity), baseColor.R, baseColor.G, baseColor.B), 0.30));
        beamBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(245 * intensity), brightCore.R, brightCore.G, brightCore.B), 0.50));
        beamBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(175 * intensity), baseColor.R, baseColor.G, baseColor.B), 0.72));
        beamBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, baseColor.R, baseColor.G, baseColor.B), 1));
        beamBrush.Freeze();
        _lightLeakBeam.Fill = beamBrush;
        _lightLeakBeam.Opacity = Math.Clamp(bell * 1.15, 0, 1);

        var rad = options.Angle * Math.PI / 180.0;
        var travel = (EaseInOutCubic(progress) - 0.5) * diag * 1.45;
        var beamTransform = new TransformGroup();
        beamTransform.Children.Add(new RotateTransform(options.Angle, _lightLeakBeam.Width / 2, _lightLeakBeam.Height / 2));
        beamTransform.Children.Add(new TranslateTransform(Math.Cos(rad) * travel, Math.Sin(rad) * travel));
        _lightLeakBeam.RenderTransform = beamTransform;

        // 3. Secondary radial lens flare
        _lightLeakFlare.Width = diag * 0.72;
        _lightLeakFlare.Height = diag * 0.72;
        var flareBrush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        flareBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(225 * intensity), 255, 255, 255), 0));
        flareBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(160 * intensity), baseColor.R, baseColor.G, baseColor.B), 0.42));
        flareBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, baseColor.R, baseColor.G, baseColor.B), 1));
        flareBrush.Freeze();
        _lightLeakFlare.Fill = flareBrush;
        _lightLeakFlare.Opacity = peak;
        var flareTravel = (progress - 0.5) * diag * 0.7;
        ApplyTranslateTransform(_lightLeakFlare, -Math.Cos(rad) * flareTravel * 0.6, -Math.Sin(rad) * flareTravel * 0.6);
    }

    private void BuildSplitVisuals()
    {
        _splitFirst.Child = _splitFirstRect;
        _splitSecond.Child = _splitSecondRect;
        _splitOverlay.Children.Add(_splitFirst);
        _splitOverlay.Children.Add(_splitSecond);
    }

    private void ApplySplit(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height, SplitTransitionOptions options)
    {
        if (progress <= 0.001 || progress >= 0.999)
        {
            _splitOverlay.Visibility = Visibility.Collapsed;
            outgoing.Opacity = progress >= 0.999 ? 0 : 1;
            incoming.Opacity = 1;
            incoming.RenderTransform = Transform.Identity;
            return;
        }

        _splitOverlay.Visibility = Visibility.Visible;
        var eased = EaseInOutCubic(progress);
        bool horizontal = options.Orientation == "Horizontal";
        double depth = options.DepthZoom / 100.0;

        // Keep live source visible for VisualBrush sampling; incoming reveals cleanly underneath.
        var splitTarget = options.Reverse ? incoming : outgoing;
        var underTarget = options.Reverse ? outgoing : incoming;

        outgoing.Opacity = options.Reverse ? 1 : 0.001;
        incoming.Opacity = options.Reverse ? 0.001 : 1;
        outgoing.RenderTransform = Transform.Identity;
        underTarget.RenderTransformOrigin = new Point(0.5, 0.5);
        double underScale = options.Reverse
            ? 1.0 - depth * eased
            : (1.0 - depth) + depth * eased;
        underTarget.RenderTransform = new ScaleTransform(underScale, underScale);

        double openAmount = options.Reverse ? (1.0 - eased) : eased;
        var seamBrush = SplitSeamBrush;

        if (!ReferenceEquals(_cachedSplitTarget, splitTarget) || _cachedSplitHorizontal != horizontal)
        {
            _cachedSplitTarget = splitTarget;
            _cachedSplitHorizontal = horizontal;
            var firstBrush = new VisualBrush(splitTarget)
            {
                Stretch = Stretch.Fill,
                Viewbox = horizontal ? new Rect(0, 0, 0.5, 1) : new Rect(0, 0, 1, 0.5),
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox
            };
            var secondBrush = new VisualBrush(splitTarget)
            {
                Stretch = Stretch.Fill,
                Viewbox = horizontal ? new Rect(0.5, 0, 0.5, 1) : new Rect(0, 0.5, 1, 0.5),
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox
            };
            RenderOptions.SetCachingHint(firstBrush, CachingHint.Cache);
            RenderOptions.SetCachingHint(secondBrush, CachingHint.Cache);
            _splitFirstRect.Fill = firstBrush;
            _splitSecondRect.Fill = secondBrush;
        }

        if (horizontal)
        {
            double halfW = width / 2.0;
            _splitFirst.Width = halfW; _splitFirst.Height = height;
            _splitFirst.HorizontalAlignment = HorizontalAlignment.Left; _splitFirst.VerticalAlignment = VerticalAlignment.Top;
            _splitFirst.BorderBrush = seamBrush; _splitFirst.BorderThickness = new Thickness(0, 0, 2, 0);
            _splitFirst.RenderTransform = new TranslateTransform(-halfW * openAmount, 0);

            _splitSecond.Width = width - halfW; _splitSecond.Height = height;
            _splitSecond.HorizontalAlignment = HorizontalAlignment.Left; _splitSecond.VerticalAlignment = VerticalAlignment.Top;
            _splitSecond.BorderBrush = seamBrush; _splitSecond.BorderThickness = new Thickness(2, 0, 0, 0);
            _splitSecond.RenderTransform = new TranslateTransform(halfW + (width - halfW) * openAmount, 0);
        }
        else
        {
            double halfH = height / 2.0;
            _splitFirst.Width = width; _splitFirst.Height = halfH;
            _splitFirst.HorizontalAlignment = HorizontalAlignment.Left; _splitFirst.VerticalAlignment = VerticalAlignment.Top;
            _splitFirst.BorderBrush = seamBrush; _splitFirst.BorderThickness = new Thickness(0, 0, 0, 2);
            _splitFirst.RenderTransform = new TranslateTransform(0, -halfH * openAmount);

            _splitSecond.Width = width; _splitSecond.Height = height - halfH;
            _splitSecond.HorizontalAlignment = HorizontalAlignment.Left; _splitSecond.VerticalAlignment = VerticalAlignment.Top;
            _splitSecond.BorderBrush = seamBrush; _splitSecond.BorderThickness = new Thickness(0, 2, 0, 0);
            _splitSecond.RenderTransform = new TranslateTransform(0, halfH + (height - halfH) * openAmount);
        }
    }

    private static Color ParseColor(string? hex, Color fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorConverter.ConvertFromString(hex) is Color parsed)
                return parsed;
        }
        catch (FormatException) { }
        return fallback;
    }

    private static Color BlendWithWhite(Color color, double amount) => Color.FromRgb(
        (byte)Math.Round(color.R + (255 - color.R) * amount),
        (byte)Math.Round(color.G + (255 - color.G) * amount),
        (byte)Math.Round(color.B + (255 - color.B) * amount));

    public void Dispose()
    {
        Reset();
        DisposeStingerVideo();
    }
}
