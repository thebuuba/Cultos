using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Culto.Core;
using LibVLCSharp.Shared;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace Culto.Desktop.Projection;

internal sealed partial class TransitionVisualEngine
{
    private static readonly ConcurrentDictionary<string, BitmapSource> LogoCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly byte[] StingerLumaAlphaLut = BuildStingerLumaAlphaLut();
    private static readonly Color StingerDarkSlateColor = Color.FromRgb(23, 27, 34);
    private static readonly SolidColorBrush StingerDarkSlateBrush = CreateFrozenSolidBrush(StingerDarkSlateColor);
    private static readonly SolidColorBrush StingerLogoImageBgBrush = CreateFrozenSolidBrush(Color.FromArgb(205, 16, 20, 28));

    private Grid _stingerHost = null!;
    private Grid _stingerProcedural = null!;
    private Border _stingerRibbonDark = null!;
    private Border _stingerRibbonAccent = null!;
    private Border _stingerRibbonGlow = null!;
    private Ellipse _stingerRingOuter = null!;
    private Ellipse _stingerRingInner = null!;
    private Border _stingerLogoBadge = null!;
    private Image _stingerLogoImage = null!;
    private Viewbox _stingerDefaultEmblem = null!;

    private readonly ScaleTransform _stingerRingOuterScale = new(1, 1);
    private readonly ScaleTransform _stingerRingInnerScale = new(1, 1);
    private readonly ScaleTransform _stingerBadgeScale = new(1, 1);
    private readonly TranslateTransform _stingerBadgeTranslate = new();
    private readonly SkewTransform _stingerRibbonDarkSkew = new();
    private readonly TranslateTransform _stingerRibbonDarkTranslate = new();
    private readonly SkewTransform _stingerRibbonAccentSkew = new();
    private readonly TranslateTransform _stingerRibbonAccentTranslate = new();
    private readonly SkewTransform _stingerRibbonGlowSkew = new();
    private readonly TranslateTransform _stingerRibbonGlowTranslate = new();

    private Color _stingerCachedAccent;
    private bool _stingerHasCachedAccent;
    private SolidColorBrush? _stingerCachedAccentBrush;
    private SolidColorBrush? _stingerCachedBadgeBorderBrush;
    private SolidColorBrush? _stingerCachedRibbonGlowBrush;
    private LinearGradientBrush? _stingerCachedSweepDarkBrush;
    private LinearGradientBrush? _stingerCachedSweepAccentBrush;
    private LinearGradientBrush? _stingerCachedSweepGlowBrush;

    // Optional video-file stinger layer (supports alpha or black-screen luma matte).
    private Image _stingerVideoImage = null!;
    private LibVLC? _stingerVlc;
    private MediaPlayer? _stingerPlayer;
    private Media? _stingerMedia;
    private CompositedVideo? _stingerDecoder;
    private string? _activeStingerVideoPath;
    private string? _activeStingerMatteMode;
    private WriteableBitmap? _stingerMatteBitmap;
    private byte[]? _stingerMatteBuffer;

    private void InitializeStingerVisuals()
    {
        _stingerHost = new Grid { Visibility = Visibility.Collapsed, IsHitTestVisible = false, ClipToBounds = true };
        _stingerProcedural = new Grid { IsHitTestVisible = false, ClipToBounds = true };

        _stingerRibbonDark = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { _stingerRibbonDarkSkew, _stingerRibbonDarkTranslate } }
        };
        _stingerRibbonAccent = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { _stingerRibbonAccentSkew, _stingerRibbonAccentTranslate } }
        };
        _stingerRibbonGlow = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { _stingerRibbonGlowSkew, _stingerRibbonGlowTranslate } }
        };

        _stingerRingOuter = new Ellipse
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _stingerRingOuterScale
        };
        _stingerRingInner = new Ellipse
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _stingerRingInnerScale
        };

        _stingerLogoImage = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(_stingerLogoImage, BitmapScalingMode.Linear);

        // Clean built-in Luxon emblem when no church logo file is configured.
        var emblemCanvas = new Canvas { Width = 64, Height = 64 };
        emblemCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 7.5,32 L 32,7.5 L 40.4,15.9 L 34.8,21.5 L 32,18.7 L 18.7,32 L 21.5,34.8 L 15.9,40.4 Z"),
            Fill = Brushes.White
        });
        emblemCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 56.5,32 L 32,56.5 L 23.6,48.1 L 29.2,42.5 L 32,45.3 L 45.3,32 L 42.5,29.2 L 48.1,23.6 Z"),
            Fill = Brushes.White,
            Opacity = 0.82
        });
        emblemCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 32,20 Q 32,32 44,32 Q 32,32 32,44 Q 32,32 20,32 Q 32,32 32,20 Z"),
            Fill = Brushes.White
        });
        _stingerDefaultEmblem = new Viewbox { Child = emblemCanvas, Stretch = Stretch.Uniform };

        var badgeInner = new Grid();
        badgeInner.Children.Add(_stingerDefaultEmblem);
        badgeInner.Children.Add(_stingerLogoImage);
        _stingerLogoBadge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(18),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { _stingerBadgeScale, _stingerBadgeTranslate } },
            CacheMode = new BitmapCache(),
            Child = badgeInner
        };

        _stingerProcedural.Children.Add(_stingerRingOuter);
        _stingerProcedural.Children.Add(_stingerRingInner);
        _stingerProcedural.Children.Add(_stingerRibbonDark);
        _stingerProcedural.Children.Add(_stingerRibbonAccent);
        _stingerProcedural.Children.Add(_stingerRibbonGlow);
        _stingerProcedural.Children.Add(_stingerLogoBadge);

        _stingerVideoImage = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
        RenderOptions.SetBitmapScalingMode(_stingerVideoImage, BitmapScalingMode.Linear);
        _stingerHost.Children.Add(_stingerProcedural);
        _stingerHost.Children.Add(_stingerVideoImage);
        OverlayRoot.Children.Add(_stingerHost);
    }

    private void HideStingerOverlay()
    {
        if (_stingerHost is not null) _stingerHost.Visibility = Visibility.Collapsed;
    }

    private void ApplyStinger(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height,
        StingerOptions options, string? logoPath)
    {
        double cut = options.CutPointPercent / 100.0;
        outgoing.Opacity = progress < cut ? 1 : 0;
        incoming.Opacity = 1;
        outgoing.RenderTransform = incoming.RenderTransform = Transform.Identity;

        if (progress <= 0.001 || progress >= 0.999)
        {
            _stingerHost.Visibility = Visibility.Collapsed;
            return;
        }

        _stingerHost.Visibility = Visibility.Visible;

        if (options.Mode == "VideoFile" && !string.IsNullOrWhiteSpace(options.VideoPath) && File.Exists(options.VideoPath))
        {
            _stingerProcedural.Visibility = Visibility.Collapsed;
            _stingerVideoImage.Visibility = Visibility.Visible;
            ApplyVideoStinger(progress, options);
            return;
        }

        StopStingerVideo();
        _stingerVideoImage.Visibility = Visibility.Collapsed;
        _stingerProcedural.Visibility = Visibility.Visible;
        ApplyProceduralLogoStinger(progress, cut, width, height, options, logoPath);
    }

    private void EnsureStingerProceduralBrushes(Color accent)
    {
        if (_stingerHasCachedAccent && _stingerCachedAccent == accent) return;
        _stingerHasCachedAccent = true;
        _stingerCachedAccent = accent;
        var bright = BlendWithWhite(accent, 0.55);

        _stingerCachedAccentBrush = CreateFrozenSolidBrush(accent);
        _stingerCachedBadgeBorderBrush = CreateFrozenSolidBrush(Color.FromArgb(140, bright.R, bright.G, bright.B));
        _stingerCachedRibbonGlowBrush = CreateFrozenSolidBrush(Color.FromArgb(200, bright.R, bright.G, bright.B));

        var darkGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        darkGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, StingerDarkSlateColor.R, StingerDarkSlateColor.G, StingerDarkSlateColor.B), 0));
        darkGrad.GradientStops.Add(new GradientStop(StingerDarkSlateColor, 0.18));
        darkGrad.GradientStops.Add(new GradientStop(StingerDarkSlateColor, 0.82));
        darkGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, StingerDarkSlateColor.R, StingerDarkSlateColor.G, StingerDarkSlateColor.B), 1));
        darkGrad.Freeze();
        _stingerCachedSweepDarkBrush = darkGrad;

        var accentGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        accentGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 0));
        accentGrad.GradientStops.Add(new GradientStop(accent, 0.5));
        accentGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1));
        accentGrad.Freeze();
        _stingerCachedSweepAccentBrush = accentGrad;

        var glowGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        glowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0));
        glowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(220, bright.R, bright.G, bright.B), 0.5));
        glowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
        glowGrad.Freeze();
        _stingerCachedSweepGlowBrush = glowGrad;
    }

    private void ApplyProceduralLogoStinger(double progress, double cut, double width, double height, StingerOptions options, string? logoPath)
    {
        var accent = ParseColor(options.AccentColor, Color.FromRgb(13, 115, 232));
        EnsureStingerProceduralBrushes(accent);

        // Configure logo visual once per path
        var logoBitmap = TryLoadLogo(logoPath);
        if (logoBitmap is not null)
        {
            if (!ReferenceEquals(_stingerLogoImage.Source, logoBitmap))
                _stingerLogoImage.Source = logoBitmap;
            _stingerLogoImage.Visibility = Visibility.Visible;
            _stingerDefaultEmblem.Visibility = Visibility.Collapsed;
            if (!ReferenceEquals(_stingerLogoBadge.Background, StingerLogoImageBgBrush))
                _stingerLogoBadge.Background = StingerLogoImageBgBrush;
        }
        else
        {
            _stingerLogoImage.Visibility = Visibility.Collapsed;
            _stingerDefaultEmblem.Visibility = Visibility.Visible;
            if (!ReferenceEquals(_stingerLogoBadge.Background, _stingerCachedAccentBrush))
                _stingerLogoBadge.Background = _stingerCachedAccentBrush;
        }

        // Normalize envelope around cut point so peak full-screen cover aligns exactly with cut.
        double envelope = progress <= cut
            ? SmoothStep(progress / Math.Max(0.05, cut))
            : SmoothStep(1.0 - (progress - cut) / Math.Max(0.05, 1.0 - cut));
        double logoSize = Math.Clamp(Math.Min(width, height) * 0.28, 72, 260);
        if (Math.Abs(_stingerLogoBadge.Width - logoSize) > 0.5)
        {
            _stingerLogoBadge.Width = logoSize;
            _stingerLogoBadge.Height = logoSize;
            _stingerLogoBadge.CornerRadius = new CornerRadius(logoSize * 0.22);
        }
        if (!ReferenceEquals(_stingerLogoBadge.BorderBrush, _stingerCachedBadgeBorderBrush))
        {
            _stingerLogoBadge.BorderBrush = _stingerCachedBadgeBorderBrush;
            _stingerLogoBadge.BorderThickness = new Thickness(2);
        }

        if (options.BuiltInStyle == "LogoBurst")
        {
            _stingerRibbonDark.Visibility = _stingerRibbonAccent.Visibility = _stingerRibbonGlow.Visibility = Visibility.Collapsed;
            _stingerRingOuter.Visibility = _stingerRingInner.Visibility = Visibility.Visible;

            double diag = Math.Sqrt(width * width + height * height) * 1.25;
            double outerScale = 0.08 + 1.05 * Math.Pow(envelope, 0.65);
            double innerScale = 0.05 + 0.98 * Math.Pow(envelope, 0.88);

            _stingerRingOuter.Width = diag; _stingerRingOuter.Height = diag;
            if (!ReferenceEquals(_stingerRingOuter.Fill, _stingerCachedAccentBrush))
                _stingerRingOuter.Fill = _stingerCachedAccentBrush;
            _stingerRingOuter.Opacity = Math.Clamp(envelope * 1.35, 0, 1);
            _stingerRingOuterScale.ScaleX = _stingerRingOuterScale.ScaleY = outerScale;

            _stingerRingInner.Width = diag * 0.94; _stingerRingInner.Height = diag * 0.94;
            if (!ReferenceEquals(_stingerRingInner.Fill, StingerDarkSlateBrush))
                _stingerRingInner.Fill = StingerDarkSlateBrush;
            _stingerRingInner.Opacity = Math.Clamp(envelope * 1.45, 0, 1);
            _stingerRingInnerScale.ScaleX = _stingerRingInnerScale.ScaleY = innerScale;

            double badgeScale = 0.55 + 0.50 * envelope;
            _stingerLogoBadge.Opacity = Math.Clamp(envelope * 1.6, 0, 1);
            _stingerBadgeScale.ScaleX = _stingerBadgeScale.ScaleY = badgeScale;
            _stingerBadgeTranslate.X = 0;
        }
        else if (options.BuiltInStyle == "LightSweep")
        {
            _stingerRingOuter.Visibility = _stingerRingInner.Visibility = Visibility.Collapsed;
            _stingerRibbonDark.Visibility = _stingerRibbonAccent.Visibility = _stingerRibbonGlow.Visibility = Visibility.Visible;

            // Luminous vertical curtain sweep synced with cut point.
            double sweep = (progress - cut) / Math.Max(0.25, Math.Max(cut, 1 - cut));
            double span = width * 1.65;

            _stingerRibbonDark.Width = width * 1.35; _stingerRibbonDark.Height = height * 1.1;
            if (!ReferenceEquals(_stingerRibbonDark.Background, _stingerCachedSweepDarkBrush))
                _stingerRibbonDark.Background = _stingerCachedSweepDarkBrush;
            _stingerRibbonDarkSkew.AngleX = 0;
            _stingerRibbonDarkTranslate.X = sweep * span;

            _stingerRibbonAccent.Width = width * 0.45; _stingerRibbonAccent.Height = height * 1.1;
            if (!ReferenceEquals(_stingerRibbonAccent.Background, _stingerCachedSweepAccentBrush))
                _stingerRibbonAccent.Background = _stingerCachedSweepAccentBrush;
            _stingerRibbonAccentSkew.AngleX = 0;
            _stingerRibbonAccentTranslate.X = sweep * span * 1.18;

            _stingerRibbonGlow.Width = width * 0.16; _stingerRibbonGlow.Height = height * 1.1;
            if (!ReferenceEquals(_stingerRibbonGlow.Background, _stingerCachedSweepGlowBrush))
                _stingerRibbonGlow.Background = _stingerCachedSweepGlowBrush;
            _stingerRibbonGlowSkew.AngleX = 0;
            _stingerRibbonGlowTranslate.X = sweep * span * 1.32;

            double badgeScale = 0.84 + 0.18 * envelope;
            _stingerLogoBadge.Opacity = Math.Clamp(envelope * 1.8, 0, 1);
            _stingerBadgeScale.ScaleX = _stingerBadgeScale.ScaleY = badgeScale;
            _stingerBadgeTranslate.X = sweep * width * 0.35;
        }
        else // Ribbon (default broadcast diagonal ribbons)
        {
            _stingerRingOuter.Visibility = _stingerRingInner.Visibility = Visibility.Collapsed;
            _stingerRibbonDark.Visibility = _stingerRibbonAccent.Visibility = _stingerRibbonGlow.Visibility = Visibility.Visible;

            double diag = Math.Sqrt(width * width + height * height);
            double sweep = (progress - cut) / Math.Max(0.25, Math.Max(cut, 1 - cut));
            double travel = sweep * (width * 1.55);

            _stingerRibbonAccent.Width = diag * 1.15; _stingerRibbonAccent.Height = diag * 1.2;
            if (!ReferenceEquals(_stingerRibbonAccent.Background, _stingerCachedAccentBrush))
                _stingerRibbonAccent.Background = _stingerCachedAccentBrush;
            _stingerRibbonAccentSkew.AngleX = -18;
            _stingerRibbonAccentTranslate.X = travel * 1.05;

            _stingerRibbonDark.Width = diag * 1.02; _stingerRibbonDark.Height = diag * 1.2;
            if (!ReferenceEquals(_stingerRibbonDark.Background, StingerDarkSlateBrush))
                _stingerRibbonDark.Background = StingerDarkSlateBrush;
            _stingerRibbonDarkSkew.AngleX = -18;
            _stingerRibbonDarkTranslate.X = travel * 0.96;

            _stingerRibbonGlow.Width = Math.Max(28, width * 0.06); _stingerRibbonGlow.Height = diag * 1.2;
            if (!ReferenceEquals(_stingerRibbonGlow.Background, _stingerCachedRibbonGlowBrush))
                _stingerRibbonGlow.Background = _stingerCachedRibbonGlowBrush;
            _stingerRibbonGlowSkew.AngleX = -18;
            _stingerRibbonGlowTranslate.X = travel * 1.16 - width * 0.32;

            double badgeScale = 0.75 + 0.28 * envelope;
            _stingerLogoBadge.Opacity = Math.Clamp(envelope * 1.85, 0, 1);
            _stingerBadgeScale.ScaleX = _stingerBadgeScale.ScaleY = badgeScale;
            _stingerBadgeTranslate.X = sweep * width * 0.28;
        }
    }

    private static SolidColorBrush CreateFrozenSolidBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void ApplyVideoStinger(double progress, StingerOptions options)
    {
        var path = options.VideoPath!;
        if (_activeStingerVideoPath != path || _stingerPlayer is null)
        {
            StopStingerVideo();
            try
            {
                _stingerVlc ??= ProjectionSurface.CreatePlaybackEngine();
                _stingerDecoder = new CompositedVideo();
                _stingerPlayer = new MediaPlayer(_stingerVlc);
                _stingerPlayer.Volume = options.AudioEnabled ? options.AudioVolume : 0;
                _stingerDecoder.Attach(_stingerPlayer);
                _stingerDecoder.FramePresented += OnStingerFramePresented;
                _stingerMedia = new Media(_stingerVlc, System.IO.Path.GetFullPath(path), FromType.FromPath);
                _stingerPlayer.Media = _stingerMedia;
                _activeStingerVideoPath = path;
                _activeStingerMatteMode = options.MatteMode;
                _stingerFrameDirty = true;
                _stingerPlayer.Play();
            }
            catch (Exception)
            {
                StopStingerVideo();
                return;
            }
        }

        if (_activeStingerMatteMode != options.MatteMode)
        {
            _activeStingerMatteMode = options.MatteMode;
            _stingerFrameDirty = true;
        }
        if (_stingerPlayer is not null)
        {
            _stingerPlayer.Volume = options.AudioEnabled ? options.AudioVolume : 0;
            // Keep scrub position synced when user drags T-Bar or editor scrubber far from playback head.
            float target = (float)Math.Clamp(progress, 0, 0.99);
            if (_stingerPlayer.Length > 0 && Math.Abs(_stingerPlayer.Position - target) > 0.08f)
                _stingerPlayer.Position = target;
        }
        if (_stingerFrameDirty) UpdateStingerVideoFrame();
    }

    private bool _stingerFrameDirty;
    private static string? _lastLogoPath;
    private static long _lastLogoCheckMs;
    private static BitmapSource? _lastLogoBitmap;

    private void OnStingerFramePresented()
    {
        _stingerFrameDirty = true;
        UpdateStingerVideoFrame();
    }

    private void UpdateStingerVideoFrame()
    {
        _stingerFrameDirty = false;
        if (_stingerDecoder?.Source is not BitmapSource src) return;
        bool useLumaBlack = _activeStingerMatteMode == "LumaBlack"
            || (_activeStingerMatteMode == "Auto" && (_activeStingerVideoPath?.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) == true));

        if (!useLumaBlack)
        {
            _stingerVideoImage.Source = src;
            return;
        }

        // Convert black-background stinger video frame to premultiplied alpha using max(R,G,B) luminance matte.
        int w = src.PixelWidth, h = src.PixelHeight;
        if (w <= 0 || h <= 0) return;
        int stride = w * 4;
        if (_stingerMatteBitmap is null || _stingerMatteBitmap.PixelWidth != w || _stingerMatteBitmap.PixelHeight != h)
        {
            _stingerMatteBitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
            _stingerMatteBuffer = new byte[stride * h];
        }

        ApplyLumaBlackKey(src, _stingerMatteBitmap, _stingerMatteBuffer!, w, h, stride);
        _stingerVideoImage.Source = _stingerMatteBitmap;
    }

    private static byte[] BuildStingerLumaAlphaLut()
    {
        var lut = new byte[256];
        for (int i = 15; i < 256; i++)
            lut[i] = (byte)Math.Min(255, (i - 14) * 255 / 241);
        return lut;
    }

    private static void ApplyLumaBlackKey(BitmapSource src, WriteableBitmap dst, byte[] buffer, int w, int h, int stride)
    {
        src.CopyPixels(buffer, stride, 0);
        if (h >= 240 && stride == w * 4)
        {
            int bands = Math.Min(Environment.ProcessorCount, 8);
            int rowsPerBand = (h + bands - 1) / bands;
            Parallel.For(0, bands, band =>
            {
                int yStart = band * rowsPerBand;
                int yEnd = Math.Min(h, yStart + rowsPerBand);
                if (yStart < yEnd)
                    ApplyLumaBlackKeyRows(buffer, w, yStart, yEnd);
            });
        }
        else if (stride == w * 4)
        {
            ApplyLumaBlackKeyRows(buffer, w, 0, h);
        }
        else
        {
            for (int i = 0; i < buffer.Length; i += 4)
            {
                byte b = buffer[i], g = buffer[i + 1], r = buffer[i + 2];
                byte max = r > g ? (r > b ? r : b) : (g > b ? g : b);
                byte a = StingerLumaAlphaLut[max];
                buffer[i] = (byte)((b * a + 128 + ((b * a + 128) >> 8)) >> 8);
                buffer[i + 1] = (byte)((g * a + 128 + ((g * a + 128) >> 8)) >> 8);
                buffer[i + 2] = (byte)((r * a + 128 + ((r * a + 128) >> 8)) >> 8);
                buffer[i + 3] = a;
            }
        }

        if (dst.BackBufferStride == stride)
        {
            dst.Lock();
            try
            {
                Marshal.Copy(buffer, 0, dst.BackBuffer, stride * h);
                dst.AddDirtyRect(new Int32Rect(0, 0, w, h));
            }
            finally { dst.Unlock(); }
        }
        else
        {
            dst.WritePixels(new Int32Rect(0, 0, w, h), buffer, stride, 0);
        }
    }

    private static void ApplyLumaBlackKeyRows(byte[] buffer, int width, int yStart, int yEnd)
    {
        var lut = StingerLumaAlphaLut;
        var pixels = MemoryMarshal.Cast<byte, uint>(buffer.AsSpan(yStart * width * 4, (yEnd - yStart) * width * 4));
        for (int i = 0; i < pixels.Length; i++)
        {
            uint px = pixels[i];
            uint b = px & 0xFFu;
            uint g = (px >> 8) & 0xFFu;
            uint r = (px >> 16) & 0xFFu;
            uint max = r > g ? (r > b ? r : b) : (g > b ? g : b);
            uint a = lut[max];
            if (a == 0)
            {
                pixels[i] = 0u;
                continue;
            }
            uint tb = b * a + 128u;
            uint tg = g * a + 128u;
            uint tr = r * a + 128u;
            uint pb = (tb + (tb >> 8)) >> 8;
            uint pg = (tg + (tg >> 8)) >> 8;
            uint pr = (tr + (tr >> 8)) >> 8;
            pixels[i] = pb | (pg << 8) | (pr << 16) | (a << 24);
        }
    }

    private void StopStingerVideo()
    {
        // Stop/dispose VLC player BEFORE disposing the pixel buffer so native callbacks cannot race.
        if (_stingerPlayer is not null)
        {
            try { _stingerPlayer.Stop(); } catch (Exception) { }
            _stingerPlayer.Dispose();
            _stingerPlayer = null;
        }
        if (_stingerDecoder is not null)
        {
            _stingerDecoder.FramePresented -= OnStingerFramePresented;
            _stingerDecoder.Dispose();
            _stingerDecoder = null;
        }
        _stingerMedia?.Dispose();
        _stingerMedia = null;
        _activeStingerVideoPath = null;
        _stingerFrameDirty = false;
        _stingerVideoImage.Source = null;
        _stingerMatteBitmap = null;
        _stingerMatteBuffer = null;
    }

    private void DisposeStingerVideo()
    {
        StopStingerVideo();
        _stingerVlc?.Dispose();
        _stingerVlc = null;
    }

    private static BitmapSource? TryLoadLogo(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var now = Environment.TickCount64;
        if (string.Equals(_lastLogoPath, path, StringComparison.Ordinal) && now - _lastLogoCheckMs < 2000)
            return _lastLogoBitmap;
        _lastLogoPath = path;
        _lastLogoCheckMs = now;
        if (!File.Exists(path)) { _lastLogoBitmap = null; return null; }
        try
        {
            var key = $"{path}|{File.GetLastWriteTimeUtc(path).Ticks}";
            _lastLogoBitmap = LogoCache.GetOrAdd(key, _ =>
            {
                using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 320;
                bmp.StreamSource = stream;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            });
            return _lastLogoBitmap;
        }
        catch (Exception)
        {
            _lastLogoBitmap = null;
            return null;
        }
    }
}
