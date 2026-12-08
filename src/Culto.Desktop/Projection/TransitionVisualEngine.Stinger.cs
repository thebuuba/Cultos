using System;
using System.Collections.Concurrent;
using System.IO;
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

        _stingerRibbonDark = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _stingerRibbonAccent = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _stingerRibbonGlow = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        _stingerRingOuter = new Ellipse { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _stingerRingInner = new Ellipse { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        _stingerLogoImage = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(_stingerLogoImage, BitmapScalingMode.HighQuality);

        // Clean built-in Eleva emblem when no church logo file is configured.
        var emblemCanvas = new Canvas { Width = 64, Height = 64 };
        emblemCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 18,16 H 48 L 44,24 H 25 L 23,30 H 42 L 38,38 H 21 L 19,44 H 46 L 42,52 H 10 Z"),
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
            Child = badgeInner
        };

        _stingerProcedural.Children.Add(_stingerRingOuter);
        _stingerProcedural.Children.Add(_stingerRingInner);
        _stingerProcedural.Children.Add(_stingerRibbonDark);
        _stingerProcedural.Children.Add(_stingerRibbonAccent);
        _stingerProcedural.Children.Add(_stingerRibbonGlow);
        _stingerProcedural.Children.Add(_stingerLogoBadge);

        _stingerVideoImage = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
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

    private void ApplyProceduralLogoStinger(double progress, double cut, double width, double height, StingerOptions options, string? logoPath)
    {
        var accent = ParseColor(options.AccentColor, Color.FromRgb(13, 115, 232));
        var bright = BlendWithWhite(accent, 0.55);
        var darkSlate = Color.FromRgb(23, 27, 34);

        // Configure logo visual once per path
        var logoBitmap = TryLoadLogo(logoPath);
        if (logoBitmap is not null)
        {
            _stingerLogoImage.Source = logoBitmap;
            _stingerLogoImage.Visibility = Visibility.Visible;
            _stingerDefaultEmblem.Visibility = Visibility.Collapsed;
            _stingerLogoBadge.Background = new SolidColorBrush(Color.FromArgb(205, 16, 20, 28));
        }
        else
        {
            _stingerLogoImage.Visibility = Visibility.Collapsed;
            _stingerDefaultEmblem.Visibility = Visibility.Visible;
            _stingerLogoBadge.Background = new SolidColorBrush(accent);
        }

        // Normalize envelope around cut point so peak full-screen cover aligns exactly with cut.
        double envelope = progress <= cut
            ? SmoothStep(progress / Math.Max(0.05, cut))
            : SmoothStep(1.0 - (progress - cut) / Math.Max(0.05, 1.0 - cut));
        double logoSize = Math.Clamp(Math.Min(width, height) * 0.28, 72, 260);
        _stingerLogoBadge.Width = logoSize;
        _stingerLogoBadge.Height = logoSize;
        _stingerLogoBadge.CornerRadius = new CornerRadius(logoSize * 0.22);
        _stingerLogoBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(140, bright.R, bright.G, bright.B));
        _stingerLogoBadge.BorderThickness = new Thickness(2);

        if (options.BuiltInStyle == "LogoBurst")
        {
            _stingerRibbonDark.Visibility = _stingerRibbonAccent.Visibility = _stingerRibbonGlow.Visibility = Visibility.Collapsed;
            _stingerRingOuter.Visibility = _stingerRingInner.Visibility = Visibility.Visible;

            double diag = Math.Sqrt(width * width + height * height) * 1.25;
            double outerScale = 0.08 + 1.05 * Math.Pow(envelope, 0.65);
            double innerScale = 0.05 + 0.98 * Math.Pow(envelope, 0.88);

            _stingerRingOuter.Width = diag; _stingerRingOuter.Height = diag;
            _stingerRingOuter.Fill = new SolidColorBrush(accent);
            _stingerRingOuter.Opacity = Math.Clamp(envelope * 1.35, 0, 1);
            _stingerRingOuter.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerRingOuter.RenderTransform = new ScaleTransform(outerScale, outerScale);

            _stingerRingInner.Width = diag * 0.94; _stingerRingInner.Height = diag * 0.94;
            _stingerRingInner.Fill = new SolidColorBrush(darkSlate);
            _stingerRingInner.Opacity = Math.Clamp(envelope * 1.45, 0, 1);
            _stingerRingInner.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerRingInner.RenderTransform = new ScaleTransform(innerScale, innerScale);

            double badgeScale = 0.55 + 0.50 * envelope;
            _stingerLogoBadge.Opacity = Math.Clamp(envelope * 1.6, 0, 1);
            _stingerLogoBadge.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerLogoBadge.RenderTransform = new ScaleTransform(badgeScale, badgeScale);
        }
        else if (options.BuiltInStyle == "LightSweep")
        {
            _stingerRingOuter.Visibility = _stingerRingInner.Visibility = Visibility.Collapsed;
            _stingerRibbonDark.Visibility = _stingerRibbonAccent.Visibility = _stingerRibbonGlow.Visibility = Visibility.Visible;

            // Luminous vertical curtain sweep synced with cut point.
            double sweep = (progress - cut) / Math.Max(0.25, Math.Max(cut, 1 - cut));
            double span = width * 1.65;

            _stingerRibbonDark.Width = width * 1.35; _stingerRibbonDark.Height = height * 1.1;
            var darkGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            darkGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, darkSlate.R, darkSlate.G, darkSlate.B), 0));
            darkGrad.GradientStops.Add(new GradientStop(darkSlate, 0.18));
            darkGrad.GradientStops.Add(new GradientStop(darkSlate, 0.82));
            darkGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, darkSlate.R, darkSlate.G, darkSlate.B), 1));
            _stingerRibbonDark.Background = darkGrad;
            _stingerRibbonDark.RenderTransform = new TranslateTransform(sweep * span, 0);

            _stingerRibbonAccent.Width = width * 0.45; _stingerRibbonAccent.Height = height * 1.1;
            var accentGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            accentGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 0));
            accentGrad.GradientStops.Add(new GradientStop(accent, 0.5));
            accentGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1));
            _stingerRibbonAccent.Background = accentGrad;
            _stingerRibbonAccent.RenderTransform = new TranslateTransform(sweep * span * 1.18, 0);

            _stingerRibbonGlow.Width = width * 0.16; _stingerRibbonGlow.Height = height * 1.1;
            var glowGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            glowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0));
            glowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(220, bright.R, bright.G, bright.B), 0.5));
            glowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
            _stingerRibbonGlow.Background = glowGrad;
            _stingerRibbonGlow.RenderTransform = new TranslateTransform(sweep * span * 1.32, 0);

            _stingerLogoBadge.Opacity = Math.Clamp(envelope * 1.8, 0, 1);
            _stingerLogoBadge.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerLogoBadge.RenderTransform = new TransformGroup
            {
                Children =
                {
                    new ScaleTransform(0.84 + 0.18 * envelope, 0.84 + 0.18 * envelope),
                    new TranslateTransform(sweep * width * 0.35, 0)
                }
            };
        }
        else // Ribbon (default broadcast diagonal ribbons)
        {
            _stingerRingOuter.Visibility = _stingerRingInner.Visibility = Visibility.Collapsed;
            _stingerRibbonDark.Visibility = _stingerRibbonAccent.Visibility = _stingerRibbonGlow.Visibility = Visibility.Visible;

            double diag = Math.Sqrt(width * width + height * height);
            double sweep = (progress - cut) / Math.Max(0.25, Math.Max(cut, 1 - cut));
            double travel = sweep * (width * 1.55);

            _stingerRibbonAccent.Width = diag * 1.15; _stingerRibbonAccent.Height = diag * 1.2;
            _stingerRibbonAccent.Background = new SolidColorBrush(accent);
            _stingerRibbonAccent.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerRibbonAccent.RenderTransform = new TransformGroup
            {
                Children = { new SkewTransform(-18, 0), new TranslateTransform(travel * 1.05, 0) }
            };

            _stingerRibbonDark.Width = diag * 1.02; _stingerRibbonDark.Height = diag * 1.2;
            _stingerRibbonDark.Background = new SolidColorBrush(darkSlate);
            _stingerRibbonDark.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerRibbonDark.RenderTransform = new TransformGroup
            {
                Children = { new SkewTransform(-18, 0), new TranslateTransform(travel * 0.96, 0) }
            };

            _stingerRibbonGlow.Width = Math.Max(28, width * 0.06); _stingerRibbonGlow.Height = diag * 1.2;
            _stingerRibbonGlow.Background = new SolidColorBrush(Color.FromArgb(200, bright.R, bright.G, bright.B));
            _stingerRibbonGlow.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerRibbonGlow.RenderTransform = new TransformGroup
            {
                Children = { new SkewTransform(-18, 0), new TranslateTransform(travel * 1.16 - width * 0.32, 0) }
            };

            _stingerLogoBadge.Opacity = Math.Clamp(envelope * 1.85, 0, 1);
            _stingerLogoBadge.RenderTransformOrigin = new Point(0.5, 0.5);
            _stingerLogoBadge.RenderTransform = new TransformGroup
            {
                Children =
                {
                    new ScaleTransform(0.75 + 0.28 * envelope, 0.75 + 0.28 * envelope),
                    new TranslateTransform(sweep * width * 0.28, 0)
                }
            };
        }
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

    private static void ApplyLumaBlackKey(BitmapSource src, WriteableBitmap dst, byte[] buffer, int w, int h, int stride)
    {
        src.CopyPixels(buffer, stride, 0);
        for (int i = 0; i < buffer.Length; i += 4)
        {
            byte b = buffer[i], g = buffer[i + 1], r = buffer[i + 2];
            byte max = r > g ? (r > b ? r : b) : (g > b ? g : b);
            // Smooth luma matte threshold suppressing near-black compression noise (< 14).
            byte a = max <= 14 ? (byte)0 : (byte)Math.Min(255, (max - 14) * 255 / 241);
            buffer[i] = (byte)(b * a / 255);
            buffer[i + 1] = (byte)(g * a / 255);
            buffer[i + 2] = (byte)(r * a / 255);
            buffer[i + 3] = a;
        }
        dst.WritePixels(new Int32Rect(0, 0, w, h), buffer, stride, 0);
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
