using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Services;
using Culto.Extensibility;

namespace Culto.Desktop.Projection;

/// <summary>
/// Extensible animated logo host surface.
/// Delegates installed native WPF extension packs (.dll) and open HTML web packages (.cultopack)
/// via CultoPackageManager, and provides a clean built-in generic "CleanFade" fallback style.
/// </summary>
public sealed class AnimatedLogoView : Grid, IDisposable
{
    private readonly BuiltInCleanFadeCanvas _builtIn = new();
    private IAnimatedLogoRenderer? _activeExtension;
    private string? _activeExtensionStyleId;
    private LogoPlaybackOptions _options = new();
    private bool _audioMuted = true;
    private int _audioVolume = 85;
    private bool _disposed;
    internal (int Width, int Height) PreferredRenderSize { get; set; }

    public bool IsReady => _activeExtension is WebAnimatedLogoRenderer web ? web.IsReady : true;
    internal string? ActiveStyleId => _activeExtensionStyleId;

    public void SetAudioState(bool muted, int volume)
    {
        _audioMuted = muted;
        _audioVolume = Math.Clamp(volume, 0, 100);
        if (_activeExtension is WebAnimatedLogoRenderer web)
            web.SetAudioState(_audioMuted, _audioVolume);
    }

    public void BeginEntrancePlayback()
    {
        if (_activeExtension is WebAnimatedLogoRenderer web)
            web.BeginEntrancePlayback();
    }

    internal void BeginAudioFadeOut(TransitionOptions options)
    {
        if (_activeExtension is WebAnimatedLogoRenderer web)
            web.BeginAudioFadeOut(options);
    }

    internal CathedralAudioOutput? DetachAudioTail() =>
        _activeExtension is WebAnimatedLogoRenderer web ? web.DetachAudioTail() : null;

    public AnimatedLogoView()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;
        Children.Add(_builtIn);
        Unloaded += (_, _) => Stop();
    }

    public bool IsAnimating => _activeExtension?.IsAnimating ?? _builtIn.IsAnimating;
    public bool IsExiting => _activeExtension?.IsExiting ?? _builtIn.IsExiting;
    public bool IsAutoPaused => _activeExtension?.IsAutoPaused ?? false;

    public static (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransform(LogoPlaybackOptions options, double progress) =>
        CultoPackageManager.Instance.ComputeOutgoingTransform((options ?? new()).Normalize(), progress);

    public static (double IncomingOpacity, double IncomingScale) ComputeIncomingTransformOnExit(LogoPlaybackOptions options, double exitProgress) =>
        CultoPackageManager.Instance.ComputeIncomingTransformOnExit((options ?? new()).Normalize(), exitProgress);

    internal static (double OutgoingOpacity, double OutgoingScale) ComputeBuiltInOutgoingTransform(double progress)
    {
        double p = Math.Clamp(progress, 0.0, 1.0);
        double fade = SmoothStepRange(0.18, 0.52, p);
        return (1.0 - fade, 1.0 + fade * 0.015);
    }

    internal static (double IncomingOpacity, double IncomingScale) ComputeBuiltInIncomingTransformOnExit(double exitProgress)
    {
        double e = Math.Clamp(exitProgress, 0.0, 1.0);
        double rev = SmoothStepRange(0.15, 0.60, e);
        return (rev, 1.02 - rev * 0.02);
    }

    public void Configure(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        EnsureRendererFor(_options.AnimatedStyle);
        if (_activeExtension is not null) _activeExtension.Configure(_options);
        else _builtIn.Configure(_options);
    }

    internal void Prewarm(LogoPlaybackOptions options)
    {
        if (_disposed) return;
        _options = (options ?? new()).Normalize();
        EnsureRendererFor(_options.AnimatedStyle);
        if (_activeExtension is WebAnimatedLogoRenderer web) web.Prewarm(_options);
        else _builtIn.Configure(_options);
    }

    public void StartEntrance(LogoPlaybackOptions options, bool externalProgressSync = false)
    {
        _options = (options ?? new()).Normalize();
        EnsureRendererFor(_options.AnimatedStyle);
        if (_activeExtension is not null) _activeExtension.StartEntrance(_options, externalProgressSync);
        else _builtIn.StartEntrance(_options, externalProgressSync);
    }

    public void ShowSettled(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        EnsureRendererFor(_options.AnimatedStyle);
        if (_activeExtension is not null) _activeExtension.ShowSettled(_options);
        else _builtIn.ShowSettled(_options);
    }

    public void SyncEntranceProgress(double progress)
    {
        if (_activeExtension is not null) _activeExtension.SyncEntranceProgress(progress);
        else _builtIn.SyncEntranceProgress(progress);
    }

    public void CompleteEntranceToLive()
    {
        if (_activeExtension is not null) _activeExtension.CompleteEntranceToLive();
        else _builtIn.CompleteEntranceToLive();
    }

    public void StartExit(LogoPlaybackOptions? options = null, bool externalProgressSync = false)
    {
        if (options is not null)
        {
            _options = options.Normalize();
            EnsureRendererFor(_options.AnimatedStyle);
        }
        if (_activeExtension is not null) _activeExtension.StartExit(_options, externalProgressSync);
        else _builtIn.StartExit(_options, externalProgressSync);
    }

    public void SyncExitProgress(double progress)
    {
        if (_activeExtension is not null) _activeExtension.SyncExitProgress(progress);
        else _builtIn.SyncExitProgress(progress);
    }

    public void SeekForCapture(LogoPlaybackOptions options, double progress, double liveTimeSeconds)
    {
        _options = (options ?? new()).Normalize();
        EnsureRendererFor(_options.AnimatedStyle);
        if (_activeExtension is not null) _activeExtension.SeekForCapture(_options, progress, liveTimeSeconds);
        else _builtIn.SeekForCapture(_options, progress, liveTimeSeconds);
    }

    public void SeekExitForCapture(LogoPlaybackOptions options, double exitProgress, double liveTimeSeconds = 4.2)
    {
        _options = (options ?? new()).Normalize();
        EnsureRendererFor(_options.AnimatedStyle);
        if (_activeExtension is not null) _activeExtension.SeekExitForCapture(_options, exitProgress, liveTimeSeconds);
        else _builtIn.SeekExitForCapture(_options, exitProgress, liveTimeSeconds);
    }

    public void Stop()
    {
        _activeExtension?.Stop();
        _builtIn.Stop();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        ReleaseExtension();
    }

    private void EnsureRendererFor(string? styleId)
    {
        var normalized = string.IsNullOrWhiteSpace(styleId) ? LogoPlaybackOptions.BuiltInCleanFadeStyle : styleId.Trim();
        if (string.Equals(_activeExtensionStyleId, normalized, StringComparison.OrdinalIgnoreCase) && _activeExtension is not null)
            return;

        if (string.Equals(normalized, LogoPlaybackOptions.BuiltInCleanFadeStyle, StringComparison.OrdinalIgnoreCase))
        {
            ReleaseExtension();
            _builtIn.Visibility = Visibility.Visible;
            return;
        }

        var renderer = CultoPackageManager.Instance.CreateLogoRenderer(normalized);
        if (renderer is null)
        {
            // Style belongs to a pack not installed on this PC: fall back cleanly to built-in CleanFade.
            ReleaseExtension();
            _builtIn.Visibility = Visibility.Visible;
            return;
        }

        _builtIn.Stop();
        _builtIn.Visibility = Visibility.Collapsed;
        ReleaseExtension();
        _activeExtension = renderer;
        _activeExtensionStyleId = normalized;
        if (renderer is WebAnimatedLogoRenderer webRenderer)
        {
            if (PreferredRenderSize is { Width: > 0, Height: > 0 } size)
                webRenderer.SetRenderSize(size.Width, size.Height);
            webRenderer.SetAudioState(_audioMuted, _audioVolume);
        }
        Children.Add(renderer.Visual);
    }

    private void ReleaseExtension()
    {
        if (_activeExtension is null) return;
        try
        {
            _activeExtension.Stop();
            Children.Remove(_activeExtension.Visual);
            _activeExtension.Dispose();
        }
        catch { }
        _activeExtension = null;
        _activeExtensionStyleId = null;
    }

    private static double SmoothStepRange(double edge0, double edge1, double x)
    {
        if (edge1 <= edge0) return x >= edge1 ? 1.0 : 0.0;
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>
    /// Built-in generic, church-neutral 60 FPS animated logo style ("Aparición Elegante").
    /// Renders the operator's custom PNG (or a subtle luminous emblem) + church name over a calm studio gradient.
    /// </summary>
    private sealed class BuiltInCleanFadeCanvas : FrameworkElement
    {
        private static readonly ConcurrentDictionary<string, BitmapSource> ImageCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Typeface TitleFace = new(new FontFamily("Poppins, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        private readonly VSyncFrameLoop _timer;
        private readonly Stopwatch _clock = new();
        private LogoPlaybackOptions _options = new();
        private BitmapSource? _customLogo;
        private bool _running;
        private bool _exiting;
        private bool _externalEntranceSync;
        private bool _externalExitSync;
        private double _entranceProgress = 1.0;
        private double _exitProgress;
        private double _liveTimeSeconds;
        private double _lastTickSeconds;

        public bool IsAnimating => _running;
        public bool IsExiting => _exiting;

        public BuiltInCleanFadeCanvas()
        {
            IsHitTestVisible = false;
            _timer = new VSyncFrameLoop(OnTick);
        }

        public void Configure(LogoPlaybackOptions options)
        {
            _options = options;
            ResolveCustomLogo();
            InvalidateVisual();
        }

        public void StartEntrance(LogoPlaybackOptions options, bool externalProgressSync)
        {
            _options = options;
            ResolveCustomLogo();
            _exiting = false;
            _externalExitSync = false;
            _externalEntranceSync = externalProgressSync;
            _entranceProgress = 0.0;
            _exitProgress = 0.0;
            _liveTimeSeconds = 0.0;
            _lastTickSeconds = 0.0;
            _running = true;
            _clock.Restart();
            _timer.Start();
            InvalidateVisual();
        }

        public void ShowSettled(LogoPlaybackOptions options)
        {
            _options = options;
            ResolveCustomLogo();
            _exiting = false;
            _externalEntranceSync = false;
            _externalExitSync = false;
            _entranceProgress = 1.0;
            _exitProgress = 0.0;
            _liveTimeSeconds = 0.0;
            _lastTickSeconds = 0.0;
            _running = true;
            _clock.Restart();
            _timer.Start();
            InvalidateVisual();
        }

        public void SyncEntranceProgress(double progress)
        {
            _entranceProgress = Math.Clamp(progress, 0.0, 1.0);
            InvalidateVisual();
        }

        public void CompleteEntranceToLive()
        {
            _externalEntranceSync = false;
            _entranceProgress = 1.0;
            InvalidateVisual();
        }

        public void StartExit(LogoPlaybackOptions options, bool externalProgressSync)
        {
            _options = options;
            _exiting = true;
            _externalExitSync = externalProgressSync;
            _exitProgress = 0.0;
            _lastTickSeconds = 0.0;
            _running = true;
            _clock.Restart();
            _timer.Start();
            InvalidateVisual();
        }

        public void SyncExitProgress(double progress)
        {
            _exitProgress = Math.Clamp(progress, 0.0, 1.0);
            InvalidateVisual();
        }

        public void SeekForCapture(LogoPlaybackOptions options, double progress, double liveTimeSeconds)
        {
            _options = options;
            ResolveCustomLogo();
            _timer.Stop();
            _running = false;
            _exiting = false;
            _entranceProgress = Math.Clamp(progress, 0.0, 1.0);
            _liveTimeSeconds = Math.Max(0.0, liveTimeSeconds);
            InvalidateVisual();
        }

        public void SeekExitForCapture(LogoPlaybackOptions options, double exitProgress, double liveTimeSeconds)
        {
            _options = options;
            ResolveCustomLogo();
            _timer.Stop();
            _running = false;
            _exiting = true;
            _exitProgress = Math.Clamp(exitProgress, 0.0, 1.0);
            _liveTimeSeconds = Math.Max(0.0, liveTimeSeconds);
            InvalidateVisual();
        }

        public void Stop()
        {
            _timer.Stop();
            _clock.Stop();
            _lastTickSeconds = 0.0;
            _running = false;
            _exiting = false;
        }

        private void OnTick()
        {
            if (!_running) return;
            double elapsed = _clock.Elapsed.TotalSeconds;
            if (_exiting)
            {
                if (!_externalExitSync)
                    _exitProgress = Math.Clamp(elapsed / Math.Max(0.4, _options.ExitMilliseconds / 1000.0), 0.0, 1.0);
                double dt = Math.Clamp(elapsed - _lastTickSeconds, 0.0, 0.1);
                _lastTickSeconds = elapsed;
                _liveTimeSeconds += dt;
                InvalidateVisual();
                if (!_externalExitSync && _exitProgress >= 1.0) Stop();
                return;
            }
            _lastTickSeconds = elapsed;
            _liveTimeSeconds = elapsed;
            if (!_externalEntranceSync && _entranceProgress < 1.0)
                _entranceProgress = Math.Clamp(elapsed / Math.Max(0.4, _options.EntranceMilliseconds / 1000.0), 0.0, 1.0);
            InvalidateVisual();
        }

        private void ResolveCustomLogo()
        {
            var path = _options.CustomSymbolPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                _customLogo = null;
                return;
            }
            _customLogo = ImageCache.GetOrAdd(path, p =>
            {
                try
                {
                    using var stream = File.Open(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 640;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
                catch { return null!; }
            });
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 1 || h <= 1) return;

            double t = _liveTimeSeconds;
            double bgAlpha, fgAlpha, fgScale, fgOffsetY;
            if (_exiting)
            {
                double e = Math.Clamp(_exitProgress, 0.0, 1.0);
                bgAlpha = 1.0 - SmoothStepRange(0.15, 0.62, e);
                fgAlpha = 1.0 - SmoothStepRange(0.35, 0.92, e);
                fgScale = 1.0 - SmoothStepRange(0.35, 0.95, e) * 0.06;
                fgOffsetY = -SmoothStepRange(0.35, 0.95, e) * (h * 0.025);
            }
            else
            {
                double p = Math.Clamp(_entranceProgress, 0.0, 1.0);
                bgAlpha = SmoothStepRange(0.18, 0.56, p);
                double enter = SmoothStepRange(0.04, 0.58, p);
                fgAlpha = enter;
                fgScale = 0.92 + enter * 0.08;
                fgOffsetY = (1.0 - enter) * (h * 0.03) + Math.Sin(t * 1.1) * (h * 0.004);
            }

            // 1. Calm nocturnal studio backdrop with subtle breathing radial light
            if (bgAlpha > 0.004)
            {
                var (cTop, cBot, cAccent) = _options.AnimatedTheme switch
                {
                    "WarmCharcoal" => (Color.FromRgb(0x1E, 0x1A, 0x16), Color.FromRgb(0x0D, 0x0B, 0x09), Color.FromRgb(0xD4, 0x9C, 0x54)),
                    "DeepEmerald"  => (Color.FromRgb(0x0B, 0x22, 0x1E), Color.FromRgb(0x05, 0x10, 0x0E), Color.FromRgb(0x3D, 0xB8, 0x9A)),
                    _              => (Color.FromRgb(0x0E, 0x1C, 0x36), Color.FromRgb(0x06, 0x0B, 0x16), Color.FromRgb(0x4A, 0x8F, 0xE7))
                };

                dc.PushOpacity(bgAlpha);
                var bgBrush = new LinearGradientBrush(cTop, cBot, new Point(0.2, 0), new Point(0.8, 1));
                bgBrush.Freeze();
                dc.DrawRectangle(bgBrush, null, new Rect(0, 0, w, h));

                double driftX = 0.5 + Math.Sin(t * 0.35) * 0.09;
                double driftY = 0.42 + Math.Cos(t * 0.28) * 0.06;
                var glow = new RadialGradientBrush
                {
                    Center = new Point(driftX, driftY),
                    GradientOrigin = new Point(driftX, driftY),
                    RadiusX = 0.55,
                    RadiusY = 0.65
                };
                glow.GradientStops.Add(new GradientStop(Color.FromArgb(62, cAccent.R, cAccent.G, cAccent.B), 0.0));
                glow.GradientStops.Add(new GradientStop(Color.FromArgb(18, cAccent.R, cAccent.G, cAccent.B), 0.5));
                glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, cAccent.R, cAccent.G, cAccent.B), 1.0));
                glow.Freeze();
                dc.DrawRectangle(glow, null, new Rect(0, 0, w, h));
                dc.Pop();
            }

            if (fgAlpha <= 0.004) return;

            // 2. Centered custom logo PNG (or minimalist geometric studio mark) + optional church name
            bool hasText = _options.ShowChurchText && !string.IsNullOrWhiteSpace(_options.ChurchName);
            double logoCenterY = (hasText ? h * 0.43 : h * 0.50) + fgOffsetY;
            double logoMaxH = h * (hasText ? 0.30 : 0.38) * fgScale;

            dc.PushOpacity(fgAlpha);
            try
            {
                if (_customLogo is not null)
                {
                    double aspect = _customLogo.PixelWidth / Math.Max(1.0, (double)_customLogo.PixelHeight);
                    double drawH = logoMaxH;
                    double drawW = drawH * aspect;
                    if (drawW > w * 0.65) { drawW = w * 0.65; drawH = drawW / Math.Max(0.1, aspect); }
                    dc.DrawImage(_customLogo, new Rect((w - drawW) * 0.5, logoCenterY - drawH * 0.5, drawW, drawH));
                }
                else
                {
                    // Clean geometric diamond + inner radiance mark (neutral placeholder when user hasn't chosen a PNG yet)
                    double r = logoMaxH * 0.36;
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb(220, 240, 246, 255)), Math.Max(2.0, h * 0.005));
                    pen.Freeze();
                    var geo = new StreamGeometry();
                    using (var g = geo.Open())
                    {
                        g.BeginFigure(new Point(w * 0.5, logoCenterY - r), false, true);
                        g.LineTo(new Point(w * 0.5 + r, logoCenterY), true, true);
                        g.LineTo(new Point(w * 0.5, logoCenterY + r), true, true);
                        g.LineTo(new Point(w * 0.5 - r, logoCenterY), true, true);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, pen, geo);

                    var inner = new RadialGradientBrush(Color.FromArgb(140, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
                    inner.Freeze();
                    dc.DrawEllipse(inner, null, new Point(w * 0.5, logoCenterY), r * 0.48, r * 0.48);
                }

                if (hasText)
                {
                    double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                    double fontSize = Math.Clamp(h * (46.0 / 720.0), 14.0, 92.0);
                    var ft = new FormattedText(_options.ChurchName, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        TitleFace, fontSize, Brushes.White, dpi)
                    {
                        MaxTextWidth = w * 0.84,
                        TextAlignment = TextAlignment.Center
                    };
                    double textY = logoCenterY + logoMaxH * 0.5 + h * 0.045;
                    dc.DrawText(ft, new Point((w - ft.MaxTextWidth) * 0.5, textY));
                }
            }
            finally
            {
                dc.Pop();
            }
        }
    }
}
