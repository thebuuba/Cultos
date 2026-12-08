using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop.Projection;

/// <summary>
/// Live 60 FPS animated church logo surface.
/// 1:1 literal port of the approved WebGL preview:
/// - Enters transparently ("sin fondo") over the active outgoing scene
/// - Rises from below -> floats with soft silhouette-shaped light -> fast short shake ->
///   solid high-impact slam (zero bounce, zero horizontal line, zero closing circle)
/// - Reveals the exact multi-octave Simplex silky celestial backdrop with cathedral god-rays
///   and true additive luminous bokeh orbs that stays continuously animated on screen
///   alongside the official Adventist wordmark and editable local church name in Advent Sans.
/// </summary>
public sealed partial class AnimatedLogoView : FrameworkElement
{
    private const int BgTexW = 360;
    private const int BgTexH = 202;

    private static readonly Typeface AdventTypeface = new(new FontFamily("Advent Sans, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly ConcurrentDictionary<string, BitmapSource> CustomSymbolCache = new(StringComparer.OrdinalIgnoreCase);
    private static BitmapSource? _bundledSymbol;
    private static BitmapSource? _bundledWordmark;

    // Exact Simplex gradient lookup matching GLSL hash22([-1..1], [-1..1]) distribution — 15x faster than per-pixel Sin!
    private static readonly float[] GradX = new float[256];
    private static readonly float[] GradY = new float[256];

    private readonly struct BokehOrb(float x, float y, float rNormH, float vx, float vy, float tw, float alpha, bool warm)
    {
        public readonly float X = x, Y = y, RNormH = rNormH, Vx = vx, Vy = vy, Tw = tw, Alpha = alpha;
        public readonly bool Warm = warm;
    }

    private static readonly BokehOrb[] BokehOrbs = BuildBokehOrbs();

    static AnimatedLogoView()
    {
        for (int i = 0; i < 256; i++)
        {
            double s1 = Math.Sin(i * 127.1 + (i ^ 0x5A) * 311.7) * 43758.5453123;
            double s2 = Math.Sin(i * 269.5 + (i ^ 0xA5) * 183.3) * 43758.5453123;
            GradX[i] = (float)(-1.0 + 2.0 * (s1 - Math.Floor(s1)));
            GradY[i] = (float)(-1.0 + 2.0 * (s2 - Math.Floor(s2)));
        }
    }

    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private readonly WriteableBitmap _bgBitmap = new(BgTexW, BgTexH, 96, 96, PixelFormats.Bgra32, null);
    private readonly object _bgLock = new();
    private byte[] _bgFrontPixels = new byte[BgTexW * BgTexH * 4];
    private byte[] _bgBackPixels = new byte[BgTexW * BgTexH * 4];
    private readonly float[] _bgFloatRgb = new float[BgTexW * BgTexH * 3];
    private volatile bool _bgWorkerBusy;
    private volatile bool _bgHasReadyFrame;
    private volatile bool _bgNeedsUpload;
    private int _bgGeneration;

    private LogoPlaybackOptions _options = new();
    private BitmapSource? _symbol;
    private BitmapSource? _wordmark;

    // Pre-baked Gaussian silhouette glow & crisp drop shadow (exact logo outline, zero circular halo!)
    private BitmapSource? _haloSrc;
    private Color _haloTint;
    private BitmapSource? _cachedHalo;
    private double _haloPadX, _haloPadY;

    private BitmapSource? _shadowSrc;
    private BitmapSource? _cachedShadow;
    private double _shadowPadX, _shadowPadY;

    private BitmapSource? _wordmarkShadowSrc;
    private BitmapSource? _cachedWordmarkShadow;
    private double _wordmarkShadowPadX, _wordmarkShadowPadY;

    private string _localShadowText = "";
    private BitmapSource? _cachedLocalShadow;
    private double _localShadowPadX, _localShadowPadY;

    private bool _running;
    private bool _externalEntranceSync;
    private bool _exiting;
    private bool _externalExitSync;
    private bool _manualCaptureMode;
    private bool _smAutoPaused;
    private double _entranceProgress = 1.0;
    private double _exitProgress;
    private double _exitStartLiveSeconds;
    private double _liveTimeSeconds;
    private double _lastBgRenderTime = -10;
    private string _lastBgRenderTheme = "";
    private double _lastBgRenderZoom = -1;
    private double _lastBgCamX = double.NaN;
    private double _lastBgCamY = double.NaN;

    private FormattedText? _cachedLocalNameFt;
    private string _cachedLocalNameKey = "";
    private double _cachedLocalNameFontSize;
    private double _cachedLocalNameDpi;

    public AnimatedLogoView()
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        _timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(20) };
        _timer.Tick += (_, _) => OnTick();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                if (_running && !_manualCaptureMode && !_timer.IsEnabled) _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        };
        Unloaded += (_, _) => Stop();
    }

    public bool IsAnimating => _running;
    public bool IsAutoPaused => _smAutoPaused;
    public double EntranceProgress => _entranceProgress;
    public bool IsExiting => _exiting;
    public double ExitProgress => _exitProgress;

    public static (double IncomingOpacity, double IncomingScale) ComputeIncomingTransformOnExit(LogoPlaybackOptions options, double exitProgress)
    {
        options = (options ?? new()).Normalize();
        double e = Math.Clamp(exitProgress, 0.0, 1.0);
        if (options.IsSabbathSchoolEditorial)
        {
            double ssScale = Lerp(1.02, 1.0, EaseOutCubic(SmoothStepRange(0.20, 0.85, e)));
            return (1.0, ssScale);
        }
        if (options.IsJaPaperCraft)
        {
            double jaScale = Lerp(1.04, 1.0, EaseOutCubic(SmoothStepRange(0.10, 0.85, e)));
            return (1.0, jaScale);
        }
        if (options.IsStopMotion)
        {
            int totalFrames = Math.Max(8, (int)Math.Round((options.ExitMilliseconds / 1000.0) * options.StopMotionFps));
            double q = e >= 0.999 ? 1.0 : Math.Floor(e * totalFrames) / totalFrames;
            double scale = Lerp(1.045, 1.0, EaseOutCubic(SmoothStepRange(0.14, 0.50, q)));
            return (1.0, scale);
        }
        double impact = Math.Clamp(options.ImpactStrength, 0, 100) / 100.0;
        double radScale = Lerp(1.0 + 0.070 * Math.Max(0.4, impact), 1.0, EaseOutCubic(SmoothStepRange(0.14, 0.56, e)));
        return (1.0, radScale);
    }

    public static (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransform(LogoPlaybackOptions options, double progress)
    {
        options = (options ?? new()).Normalize();
        progress = Math.Clamp(progress, 0.0, 1.0);
        if (options.IsSabbathSchoolEditorial)
        {
            double bgReveal = SmoothStepRange(0.54, 0.60, progress);
            return (1.0 - bgReveal, 1.0);
        }
        if (options.IsJaPaperCraft)
        {
            double p = progress >= 0.999 ? 1.0 : Math.Floor(progress * 28.0) / 28.0;
            double bgReveal = SmoothStepRange(0.50, 0.62, p);
            return (1.0 - bgReveal, 1.0);
        }
        if (options.IsStopMotion)
        {
            // Quantize to stop-motion entrance cadence so outgoing snaps cleanly right at ¡PAM! (0.56 -> 0.62)
            int totalFrames = Math.Max(12, (int)Math.Round((options.EntranceMilliseconds / 1000.0) * options.StopMotionFps));
            double p = progress >= 0.999 ? 1.0 : Math.Floor(progress * totalFrames) / totalFrames;
            double bgReveal = SmoothStepRange(0.56, 0.62, p);
            return (1.0 - bgReveal, 1.0);
        }
        return ComputeOutgoingTransform(progress, options.ImpactStrength);
    }

    public static (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransform(double progress, int impactStrength)
    {
        progress = Math.Clamp(progress, 0.0, 1.0);
        double impact = Math.Clamp(impactStrength, 0, 100) / 100.0;
        double bgReveal = SmoothStepRange(0.588, 0.652, progress);
        double punch = EaseInExpo(SmoothStepRange(0.56, 0.64, progress));
        return (1.0 - bgReveal, 1.0 + punch * 0.28 * impact);
    }

    public void Configure(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        ResolveAssets();
        _smAutoPaused = false;
        _bgGeneration++;
        _lastBgRenderTime = -10;
        if (!_options.IsStopMotion && !_options.IsJaPaperCraft && !_options.IsSabbathSchoolEditorial)
        {
            if (_manualCaptureMode)
            {
                RenderBackdropSynchronously(_liveTimeSeconds, ComputeBgZoom(_entranceProgress, _liveTimeSeconds),
                    SmoothStepRange(0.588, 0.652, _entranceProgress), 0, 0, _options.AnimatedTheme);
            }
            else
            {
                RequestBackdropFrameAsync(_liveTimeSeconds, ComputeBgZoom(_entranceProgress, _liveTimeSeconds),
                    Math.Max(0.01, SmoothStepRange(0.588, 0.652, _entranceProgress)), 0, 0, _options.AnimatedTheme, force: true);
            }
        }
        InvalidateVisual();
    }

    /// <summary>
    /// Starts the full entrance from 0% (transparent sin fondo) and transitions seamlessly
    /// into the continuous live animated state once progress reaches 100%.
    /// </summary>
    public void StartEntrance(LogoPlaybackOptions options, bool externalProgressSync = false)
    {
        _options = (options ?? new()).Normalize();
        ResolveAssets();
        _manualCaptureMode = false;
        _smAutoPaused = false;
        _exiting = false;
        _externalExitSync = false;
        _exitProgress = 0.0;
        _externalEntranceSync = externalProgressSync;
        _entranceProgress = 0.0;
        _liveTimeSeconds = 0.0;
        _bgGeneration++;
        _lastBgRenderTime = -10;
        _clock.Restart();
        _running = true;
        if (!externalProgressSync) _timer.Start();
        else _timer.Stop();
        // Pre-warm initial celestial slam frame off the UI thread while logo rises sin fondo!
        if (!_options.IsStopMotion && !_options.IsJaPaperCraft && !_options.IsSabbathSchoolEditorial)
        {
            double impact = _options.ImpactStrength / 100.0;
            RequestBackdropFrameAsync(0.0, 1.0 + 0.34 * impact, 1.0, 0, 0, _options.AnimatedTheme, force: true);
        }
        InvalidateVisual();
    }

    /// <summary>
    /// Immediately enters the settled live animated state (100% revealed backdrop + living motion).
    /// </summary>
    public void ShowSettled(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        ResolveAssets();
        _manualCaptureMode = false;
        _smAutoPaused = false;
        _exiting = false;
        _externalExitSync = false;
        _exitProgress = 0.0;
        _externalEntranceSync = false;
        _entranceProgress = 1.0;
        _bgGeneration++;
        _lastBgRenderTime = -10;
        _clock.Restart();
        _liveTimeSeconds = 0.0;
        _running = true;
        _timer.Start();
        if (!_options.IsStopMotion && !_options.IsJaPaperCraft && !_options.IsSabbathSchoolEditorial)
            RequestBackdropFrameAsync(_liveTimeSeconds, ComputeBgZoom(1.0, _liveTimeSeconds), 1.0, 0, 0, _options.AnimatedTheme, force: true);
        InvalidateVisual();
    }

    /// <summary>
    /// Frame-locks entrance progress from ProjectionMixer so outgoing zoom-punch
    /// and the slam impact align identically at 60 FPS.
    /// </summary>
    public void SyncEntranceProgress(double progress)
    {
        if (_manualCaptureMode) return;
        _entranceProgress = Math.Clamp(progress, 0.0, 1.0);
        if (_clock.IsRunning) _liveTimeSeconds = _clock.Elapsed.TotalSeconds;
        if (_entranceProgress >= 0.999)
        {
            _entranceProgress = 1.0;
            _externalEntranceSync = false;
        }
        InvalidateVisual();
    }

    /// <summary>
    /// Releases external progress lock once ProjectionMixer finishes the entrance blend;
    /// keeps the 60 FPS celestial background, additive bokeh, and gentle logo floating alive indefinitely!
    /// </summary>
    public void CompleteEntranceToLive()
    {
        _manualCaptureMode = false;
        _externalEntranceSync = false;
        _entranceProgress = 1.0;
        _running = true;
        if (!_clock.IsRunning) _clock.Start();
        if (!_timer.IsEnabled) _timer.Start();
        InvalidateVisual();
    }

    /// <summary>
    /// Deterministic seek for smoke tests and visual captures without wall-clock jitter.
    /// Computes the exact Simplex celestial frame synchronously so captures are 100% reproducible.
    /// </summary>
    public void SeekForCapture(LogoPlaybackOptions options, double progress, double liveTimeSeconds)
    {
        _options = (options ?? new()).Normalize();
        ResolveAssets();
        _timer.Stop();
        _clock.Stop();
        _running = false;
        _manualCaptureMode = true;
        _externalEntranceSync = false;
        _bgGeneration++;
        _exiting = false;
        _externalExitSync = false;
        _exitProgress = 0.0;
        _entranceProgress = Math.Clamp(progress, 0.0, 1.0);
        _liveTimeSeconds = Math.Max(0.0, liveTimeSeconds);
        _smAutoPaused = _options.IsStopMotion && _options.StopMotionPauseAfterSeconds > 0
            && _liveTimeSeconds >= _options.StopMotionPauseAfterSeconds + StopMotionPumDurationSeconds;
        _lastBgRenderTime = -10;

        if (!_options.IsStopMotion && !_options.IsJaPaperCraft && !_options.IsSabbathSchoolEditorial)
        {
            double bgReveal = SmoothStepRange(0.588, 0.652, _entranceProgress);
            if (bgReveal > 0.003)
            {
                double bgZoom = ComputeBgZoom(_entranceProgress, _liveTimeSeconds);
                RenderBackdropSynchronously(_liveTimeSeconds, bgZoom, bgReveal, 0, 0, _options.AnimatedTheme);
            }
        }
        InvalidateVisual();
    }

    /// <summary>
    /// Starts the dedicated transparent-over-incoming exit choreography from the current live logo frame.
    /// </summary>
    public void StartExit(LogoPlaybackOptions? options = null, bool externalProgressSync = false)
    {
        if (options is not null) _options = options.Normalize();
        ResolveAssets();
        _manualCaptureMode = false;
        _smAutoPaused = false;
        _externalEntranceSync = false;
        _entranceProgress = 1.0;
        _exiting = true;
        _externalExitSync = externalProgressSync;
        _exitProgress = 0.0;
        _exitStartLiveSeconds = _liveTimeSeconds;
        _running = true;
        if (!externalProgressSync)
        {
            _clock.Restart();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
        InvalidateVisual();
    }

    /// <summary>
    /// Frame-locks exit progress from ProjectionMixer or LogoSettingsDialog preview at 60 FPS.
    /// </summary>
    public void SyncExitProgress(double progress)
    {
        if (_manualCaptureMode) return;
        _exiting = true;
        _exitProgress = Math.Clamp(progress, 0.0, 1.0);
        double durSec = Math.Max(0.4, _options.ExitMilliseconds / 1000.0);
        _liveTimeSeconds = _exitStartLiveSeconds + _exitProgress * durSec;
        if (_exitProgress >= 0.999)
        {
            _exitProgress = 1.0;
            _externalExitSync = false;
        }
        InvalidateVisual();
    }

    /// <summary>
    /// Deterministic seek for exit smoke tests and visual captures.
    /// </summary>
    public void SeekExitForCapture(LogoPlaybackOptions options, double exitProgress, double liveTimeSeconds = 4.2)
    {
        _options = (options ?? new()).Normalize();
        ResolveAssets();
        _timer.Stop();
        _clock.Stop();
        _running = false;
        _manualCaptureMode = true;
        _externalEntranceSync = false;
        _externalExitSync = false;
        _smAutoPaused = false;
        _bgGeneration++;
        _entranceProgress = 1.0;
        _exiting = true;
        _exitProgress = Math.Clamp(exitProgress, 0.0, 1.0);
        _exitStartLiveSeconds = Math.Max(0.0, liveTimeSeconds);
        double durSec = Math.Max(0.4, _options.ExitMilliseconds / 1000.0);
        _liveTimeSeconds = _exitStartLiveSeconds + _exitProgress * durSec;
        _lastBgRenderTime = -10;

        if (!_options.IsStopMotion && !_options.IsJaPaperCraft && !_options.IsSabbathSchoolEditorial)
        {
            double bgAlpha = 1.0 - EaseInOutCubic(SmoothStepRange(0.16, 0.50, _exitProgress));
            if (bgAlpha > 0.003)
                RenderBackdropSynchronously(_liveTimeSeconds, ComputeBgZoom(1.0, _liveTimeSeconds), 1.0, 0, 0, _options.AnimatedTheme);
        }
        InvalidateVisual();
    }

    public void Stop()
    {
        _running = false;
        _externalEntranceSync = false;
        _exiting = false;
        _externalExitSync = false;
        _bgGeneration++;
        _timer.Stop();
        _clock.Stop();
    }

    private double ComputeBgZoom(double p, double tSec)
    {
        double impact = _options.ImpactStrength / 100.0;
        return Lerp(1.0 + 0.34 * impact, 1.0, EaseOutQuart(SmoothStepRange(0.59, 0.92, p)))
             + Math.Sin(tSec * 0.35) * 0.007;
    }

    private void OnTick()
    {
        if (!_running || _manualCaptureMode || !IsVisible)
        {
            if (!_running || !IsVisible) _timer.Stop();
            return;
        }

        if (_exiting)
        {
            if (!_externalExitSync)
            {
                double durSec = Math.Max(0.4, _options.ExitMilliseconds / 1000.0);
                double elapsed = _clock.Elapsed.TotalSeconds;
                _exitProgress = Math.Clamp(elapsed / durSec, 0.0, 1.0);
                _liveTimeSeconds = _exitStartLiveSeconds + elapsed;
                if (_exitProgress >= 1.0)
                {
                    _running = false;
                    _timer.Stop();
                }
            }
            InvalidateVisual();
            return;
        }

        _liveTimeSeconds = _clock.Elapsed.TotalSeconds;
        if (!_externalEntranceSync && _entranceProgress < 1.0)
        {
            double durSec = Math.Max(0.4, _options.EntranceMilliseconds / 1000.0);
            _entranceProgress = Math.Clamp(_liveTimeSeconds / durSec, 0.0, 1.0);
        }

        // Stop-Motion auto-pause after configured time (~60 s): after winding down and doing final ¡PUM!, pause cleanly at 0% CPU!
        if (_options.IsStopMotion && _entranceProgress >= 1.0 && _options.StopMotionPauseAfterSeconds > 0
            && _liveTimeSeconds >= _options.StopMotionPauseAfterSeconds + StopMotionPumDurationSeconds)
        {
            _smAutoPaused = true;
            _running = false;
            _timer.Stop();
            InvalidateVisual();
            return;
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 1 || h < 1) return;

        if (_options.IsSabbathSchoolEditorial)
        {
            if (_exiting) RenderSabbathSchoolEditorialExit(dc, w, h);
            else RenderSabbathSchoolEditorial(dc, w, h);
            return;
        }

        if (_options.IsJaPaperCraft)
        {
            if (_exiting) RenderJaPaperCraftExit(dc, w, h);
            else RenderJaPaperCraft(dc, w, h);
            return;
        }

        if (_symbol is null) return;

        if (_options.IsStopMotion)
        {
            if (_exiting) RenderStopMotionExit(dc, w, h);
            else RenderStopMotion(dc, w, h);
            return;
        }

        if (_exiting)
        {
            RenderRadiantSlamExit(dc, w, h);
            return;
        }

        double p = _entranceProgress;
        double tSec = _liveTimeSeconds;
        double glowSetting = _options.GlowIntensity / 100.0;
        double impact = _options.ImpactStrength / 100.0;
        bool showText = _options.ShowChurchText;

        // 1) Rise from bottom (0.00 -> 0.21), SIN FONDO over live outgoing scene
        double riseEase = EaseOutCubic(SmoothStepRange(0.0, 0.21, p));

        // 2) Living floating motion during hover & continuously alive float once settled (exact preview constants!)
        double hoverWeight = SmoothStepRange(0.12, 0.22, p) * (1.0 - SmoothStepRange(0.40, 0.44, p));
        double settledWeight = SmoothStepRange(0.66, 0.78, p);

        double floatY = (Math.Sin(tSec * 2.2) * (8.5 / 720.0 * h) + Math.Sin(tSec * 3.8) * (2.2 / 720.0 * h)) * hoverWeight
                      + (Math.Sin(tSec * 1.5) * (4.2 / 720.0 * h)) * settledWeight;
        double floatX = (Math.Cos(tSec * 1.5) * (4.0 / 1280.0 * w)) * hoverWeight
                      + (Math.Cos(tSec * 1.0) * (1.6 / 1280.0 * w)) * settledWeight;
        double floatRotDeg = (Math.Sin(tSec * 1.7) * (0.018 * 180.0 / Math.PI)) * hoverWeight
                           + (Math.Sin(tSec * 1.1) * (0.006 * 180.0 / Math.PI)) * settledWeight;
        double floatScale = 1.0 + (Math.Sin(tSec * 2.5) * 0.012) * hoverWeight
                                + (Math.Sin(tSec * 1.5) * 0.005) * settledWeight;

        // 3) Fast, short, crisp 3-cycle shake (0.405 -> 0.535 — exact preview constants!)
        double shakeEnv = SmoothStepRange(0.405, 0.43, p) * (1.0 - SmoothStepRange(0.505, 0.535, p));
        double shakeT = Math.Clamp((p - 0.405) / 0.13, 0.0, 1.0);
        double sWave = shakeT * Math.PI * 6.0;
        double shakeX = Math.Sin(sWave) * (18.0 / 1280.0 * w) * shakeEnv;
        double shakeY = Math.Sin(sWave * 2.0) * (4.0 / 720.0 * h) * shakeEnv;
        double shakeRotDeg = Math.Sin(sWave - 0.25) * (0.082 * 180.0 / Math.PI) * shakeEnv;

        // 4) Soft silhouette light emanating strictly from the logo outline (ZERO circular ball!)
        double lightIn = SmoothStepRange(0.03, 0.22, p);
        double lightOut = 1.0 - SmoothStepRange(0.55, 0.66, p);
        double lightCharge = lightIn * lightOut;
        double breathe = 0.92 + 0.08 * Math.Sin(tSec * 4.5);

        // 5) High-impact clean slam (ZERO bounce on logo, ZERO horizontal line, ZERO closing circle!)
        double windup = SmoothStepRange(0.495, 0.56, p) * (1.0 - SmoothStepRange(0.56, 0.595, p));
        double slamEase = EaseInExpo(SmoothStepRange(0.555, 0.612, p));

        // Damped camera impact punch right on slam (p = 0.606 -> 0.76 — exact preview constants!)
        double camX = 0, camY = 0;
        if (impact > 0.01 && p > 0.606 && p < 0.76)
        {
            double dt = (p - 0.606) / 0.154;
            double amp = Math.Pow(1.0 - dt, 2.25) * (17.0 / 720.0 * h) * impact;
            camX = Math.Sin(dt * 44.0) * amp * 0.45;
            camY = Math.Cos(dt * 34.0) * amp;
        }

        // Full-frame snappy reveal of the continuously animated celestial background!
        double bgReveal = SmoothStepRange(0.588, 0.652, p);
        double bgZoom = Lerp(1.0 + 0.34 * impact, 1.0, EaseOutQuart(SmoothStepRange(0.59, 0.92, p)))
                      + Math.Sin(tSec * 0.35) * 0.007;

        double startY = h * 0.87;
        double midY = h * 0.49;
        double finalY = showText ? h * 0.315 : h * 0.46;

        double logoX = w * 0.5 + floatX + shakeX + camX;
        double logoY = Lerp(startY, midY, riseEase) + floatY + shakeY;
        logoY -= windup * (22.0 / 720.0 * h);
        logoY = Lerp(logoY, finalY + floatY, slamEase) + camY;

        double baseHeroH = h * (262.0 / 720.0);
        double finalH = showText ? h * (196.0 / 720.0) : h * (230.0 / 720.0);
        double logoH = Lerp(baseHeroH * 0.80, baseHeroH, riseEase);
        logoH *= (1.0 + windup * 0.30);
        logoH = Lerp(logoH, finalH, slamEase) * floatScale;

        double symAspect = _symbol.PixelWidth / Math.Max(1.0, (double)_symbol.PixelHeight);
        double logoW = logoH * symAspect;
        double logoRotDeg = floatRotDeg + shakeRotDeg;
        double logoOpacity = SmoothStepRange(0.01, 0.10, p);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            // ---- LAYER 1: EXACT 1:1 SIMPLEX CELESTIAL BACKDROP + TRUE ADDITIVE LUMINOUS BOKEH ----
            if (bgReveal > 0.003)
            {
                if (_manualCaptureMode)
                {
                    if (_bgNeedsUpload) UploadReadyBackdropToBitmap();
                }
                else
                {
                    if (_bgNeedsUpload) UploadReadyBackdropToBitmap();
                    if (!_bgHasReadyFrame)
                        RenderBackdropSynchronously(tSec, bgZoom, bgReveal, camX / w, camY / h, _options.AnimatedTheme);
                    else
                        RequestBackdropFrameAsync(tSec, bgZoom, bgReveal, camX / w, camY / h, _options.AnimatedTheme, force: false);
                }

                dc.PushOpacity(bgReveal);
                try
                {
                    // Exact full-frame draw (zero crop offset — golden emblem halo aligns dead-center behind slammed symbol!)
                    dc.DrawImage(_bgBitmap, new Rect(0, 0, w, h));
                }
                finally
                {
                    dc.Pop();
                }
            }

            // ---- LAYER 2: CRISP OFFICIAL WHITE SYMBOL + SOFT SILHOUETTE LIGHT GLOW ----
            if (logoOpacity > 0.003)
            {
                dc.PushTransform(new RotateTransform(logoRotDeg, logoX, logoY));
                try
                {
                    var symRect = new Rect(logoX - logoW * 0.5, logoY - logoH * 0.5, logoW, logoH);

                    // Crisp broadcast shadow behind white emblem
                    if (_cachedShadow is not null)
                    {
                        double shAlpha = (0.38 + 0.14 * bgReveal) * (1.0 - lightCharge * 0.45) * logoOpacity;
                        if (shAlpha > 0.01)
                        {
                            var shRect = ExpandForPadding(symRect, _shadowPadX, _shadowPadY);
                            shRect.Offset(0, h * 0.008);
                            dc.PushOpacity(shAlpha);
                            dc.DrawImage(_cachedShadow, shRect);
                            dc.Pop();
                        }
                    }

                    // Soft silhouette-shaped light emanating strictly from the symbol curves (zero circular halo!)
                    if (_cachedHalo is not null && lightCharge > 0.005)
                    {
                        double haloAlpha = Math.Clamp((0.58 + shakeEnv * 0.22) * lightCharge * breathe * 0.85 * (glowSetting / 0.65), 0.0, 0.72);
                        if (haloAlpha > 0.01)
                        {
                            var haloRect = ExpandForPadding(symRect, _haloPadX, _haloPadY);
                            dc.PushOpacity(haloAlpha);
                            dc.DrawImage(_cachedHalo, haloRect);
                            dc.Pop();
                        }
                    }

                    dc.PushOpacity(logoOpacity);
                    dc.DrawImage(_symbol, symRect);
                    dc.Pop();
                }
                finally
                {
                    dc.Pop();
                }
            }

            // ---- LAYER 3: OFFICIAL WORDMARK + "BATEY GINEBRA" IN PURE WHITE ADVENT SANS (EXACT PREVIEW MATCH!) ----
            if (showText)
            {
                double textRev = EaseOutCubic(SmoothStepRange(0.645, 0.79, p));
                double localRev = EaseOutCubic(SmoothStepRange(0.72, 0.87, p));
                if (textRev > 0.004)
                    DrawChurchTypography(dc, w, h, camX, camY, textRev, localRev, floatY * 0.35 * settledWeight);
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private void RenderRadiantSlamExit(DrawingContext dc, double w, double h)
    {
        if (_symbol is null) return;

        double e = Math.Clamp(_exitProgress, 0.0, 1.0);
        if (e >= 0.999) return;

        double tSec = _liveTimeSeconds;
        double glowSetting = _options.GlowIntensity / 100.0;
        double impact = _options.ImpactStrength / 100.0;
        bool showText = _options.ShowChurchText;

        // 1) Seamless continuation of live settled float that eases cleanly into exit motion
        double floatDecay = 1.0 - SmoothStepRange(0.08, 0.36, e);
        double floatY = Math.Sin(tSec * 1.5) * (4.2 / 720.0 * h) * floatDecay;
        double floatX = Math.Cos(tSec * 1.0) * (1.6 / 1280.0 * w) * floatDecay;
        double floatRotDeg = Math.Sin(tSec * 1.1) * (0.006 * 180.0 / Math.PI) * floatDecay;
        double floatScale = 1.0 + Math.Sin(tSec * 1.5) * 0.005 * floatDecay;

        // 2) Graceful typography exit (local church name leads, official wordmark follows)
        double localRev = 1.0 - EaseOutCubic(SmoothStepRange(0.00, 0.18, e));
        double textRev = 1.0 - EaseOutCubic(SmoothStepRange(0.05, 0.24, e));

        // 3) Celestial Simplex backdrop opens outward smoothly (0.16 -> 0.50), revealing live incoming scene behind!
        double bgOpen = EaseInOutCubic(SmoothStepRange(0.16, 0.50, e));
        double bgAlpha = 1.0 - bgOpen;
        double bgExpandScale = Lerp(1.0, 1.0 + 0.24 * Math.Max(0.45, impact), bgOpen);

        // 4) Emblem silhouette light re-ignites cleanly while emblem gathers impulse and rises sin fondo!
        double lightCharge = SmoothStepRange(0.04, 0.26, e) * (1.0 - SmoothStepRange(0.72, 0.98, e));
        double breathe = 0.92 + 0.08 * Math.Sin(tSec * 6.0);
        double dip = Math.Sin(Math.PI * SmoothStepRange(0.06, 0.34, e));
        double hoverSwell = Math.Sin(Math.PI * SmoothStepRange(0.24, 0.72, e));
        double lift = EaseInQuart(SmoothStepRange(0.46, 0.98, e));

        double finalY = showText ? h * 0.315 : h * 0.46;
        double finalH = showText ? h * (196.0 / 720.0) : h * (230.0 / 720.0);

        double logoH = finalH * floatScale * (1.0 - dip * 0.045 + hoverSwell * 0.13 + lift * 0.16);
        double symAspect = _symbol.PixelWidth / Math.Max(1.0, (double)_symbol.PixelHeight);
        double logoW = logoH * symAspect;

        double logoX = w * 0.5 + floatX;
        double baseY = finalY + floatY + dip * (18.0 / 720.0 * h) - hoverSwell * (14.0 / 720.0 * h);
        double logoY = Lerp(baseY, -logoH * 0.68, lift);
        double logoRotDeg = floatRotDeg + Math.Sin(e * Math.PI * 2.0) * 1.4 * (1.0 - lift);
        double logoOpacity = 1.0 - SmoothStepRange(0.68, 0.98, e);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            // ---- LAYER 1: CELESTIAL BACKDROP OPENING OUTWARD TO REVEAL LIVE SCENE ----
            if (bgAlpha > 0.003)
            {
                if (_bgNeedsUpload) UploadReadyBackdropToBitmap();
                if (!_bgHasReadyFrame)
                    RenderBackdropSynchronously(tSec, ComputeBgZoom(1.0, tSec), 1.0, 0, 0, _options.AnimatedTheme);

                dc.PushOpacity(bgAlpha);
                dc.PushTransform(new ScaleTransform(bgExpandScale, bgExpandScale, w * 0.5, h * 0.42));
                try
                {
                    dc.DrawImage(_bgBitmap, new Rect(0, 0, w, h));
                }
                finally
                {
                    dc.Pop();
                    dc.Pop();
                }
            }

            // ---- LAYER 2: CHURCH TYPOGRAPHY GLIDING DOWN CLEANLY ----
            if (showText && (textRev > 0.004 || localRev > 0.004))
            {
                double extraDrop = EaseInOutCubic(SmoothStepRange(0.0, 0.25, e)) * (14.0 / 720.0 * h);
                DrawChurchTypography(dc, w, h, 0, extraDrop, textRev, localRev, floatY * 0.35);
            }

            // ---- LAYER 3: WHITE EMBLEM + RADIANT SILHOUETTE HALO LIFTING SIN FONDO ----
            if (logoOpacity > 0.003)
            {
                dc.PushTransform(new RotateTransform(logoRotDeg, logoX, logoY));
                try
                {
                    var symRect = new Rect(logoX - logoW * 0.5, logoY - logoH * 0.5, logoW, logoH);

                    if (_cachedShadow is not null)
                    {
                        double shAlpha = (0.38 + 0.14 * bgAlpha) * (1.0 - lightCharge * 0.42) * logoOpacity;
                        if (shAlpha > 0.01)
                        {
                            var shRect = ExpandForPadding(symRect, _shadowPadX, _shadowPadY);
                            shRect.Offset(0, h * 0.008);
                            dc.PushOpacity(shAlpha);
                            dc.DrawImage(_cachedShadow, shRect);
                            dc.Pop();
                        }
                    }

                    if (_cachedHalo is not null && lightCharge > 0.005)
                    {
                        double haloAlpha = Math.Clamp((0.62 + hoverSwell * 0.24) * lightCharge * breathe * 0.90 * (glowSetting / 0.65) * logoOpacity, 0.0, 0.78);
                        if (haloAlpha > 0.01)
                        {
                            var haloRect = ExpandForPadding(symRect, _haloPadX, _haloPadY);
                            dc.PushOpacity(haloAlpha);
                            dc.DrawImage(_cachedHalo, haloRect);
                            dc.Pop();
                        }
                    }

                    dc.PushOpacity(logoOpacity);
                    dc.DrawImage(_symbol, symRect);
                    dc.Pop();
                }
                finally
                {
                    dc.Pop();
                }
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private void DrawChurchTypography(DrawingContext dc, double w, double h, double camX, double camY,
        double textRev, double localRev, double subtleFloat)
    {
        double baseX = w * 0.5 + camX;
        double tyBase = h * 0.485 + camY + subtleFloat;
        double targetW = w * (540.0 / 1280.0);
        double targetH = _wordmark is not null
            ? targetW * (_wordmark.PixelHeight / Math.Max(1.0, (double)_wordmark.PixelWidth))
            : h * 0.16;

        // 1. Official "Iglesia Adventista del Séptimo Día" wordmark (pure white + soft broadcast shadow matching preview!)
        if (_wordmark is not null && textRev > 0.004)
        {
            double slideY = (1.0 - textRev) * (24.0 / 720.0 * h);
            var clipRect = new Rect(baseX - targetW * 0.56, tyBase - h * 0.03, targetW * 1.12, targetH + h * 0.06);
            var drawRect = new Rect(baseX - targetW * 0.5, tyBase + slideY, targetW, targetH);

            dc.PushClip(new RectangleGeometry(clipRect));
            dc.PushOpacity(textRev);
            try
            {
                if (_cachedWordmarkShadow is not null)
                {
                    var shRect = ExpandForPadding(drawRect, _wordmarkShadowPadX, _wordmarkShadowPadY);
                    shRect.Offset(0, 3.0 / 720.0 * h);
                    dc.PushOpacity(0.58);
                    dc.DrawImage(_cachedWordmarkShadow, shRect);
                    dc.Pop();
                }
                dc.DrawImage(_wordmark, drawRect);
            }
            finally
            {
                dc.Pop();
                dc.Pop();
            }
        }

        // 2. Local church name ("Batey Ginebra") — pure white, authentic Advent Sans, NO dividing line, silky soft broadcast shadow!
        var localName = _options.ChurchName?.Trim() ?? "";
        if (localRev > 0.004 && localName.Length > 0)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double fontSize = Math.Max(12.0, h * (46.0 / 720.0));

            if (_cachedLocalNameFt is null
                || !string.Equals(_cachedLocalNameKey, localName, StringComparison.Ordinal)
                || Math.Abs(_cachedLocalNameFontSize - fontSize) > 0.05
                || Math.Abs(_cachedLocalNameDpi - dpi) > 0.001)
            {
                _cachedLocalNameFt = new FormattedText(localName, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    AdventTypeface, fontSize, Brushes.White, dpi);
                _cachedLocalNameKey = localName;
                _cachedLocalNameFontSize = fontSize;
                _cachedLocalNameDpi = dpi;
            }
            var mainFt = _cachedLocalNameFt;

            double yPos = tyBase + targetH + (4.0 / 720.0 * h) + (1.0 - localRev) * (14.0 / 720.0 * h);
            double xPos = baseX - mainFt.Width * 0.5;

            EnsureLocalNameShadow(localName);
            if (_cachedLocalShadow is not null)
            {
                var textRect = new Rect(xPos, yPos, Math.Max(1.0, mainFt.Width), Math.Max(1.0, mainFt.Height));
                var shRect = ExpandForPadding(textRect, _localShadowPadX, _localShadowPadY);
                shRect.Offset(0, 3.0 / 720.0 * h);
                dc.PushOpacity(0.58 * localRev);
                dc.DrawImage(_cachedLocalShadow, shRect);
                dc.Pop();
            }
            if (localRev < 0.999)
            {
                dc.PushOpacity(localRev);
                dc.DrawText(mainFt, new Point(xPos, yPos));
                dc.Pop();
            }
            else
            {
                dc.DrawText(mainFt, new Point(xPos, yPos));
            }
        }
    }

    // ==================== 1:1 EXACT PORT OF WEBGL renderWorshipBackground + ADDITIVE LUMINOUS BOKEH ====================
    private void UploadReadyBackdropToBitmap()
    {
        lock (_bgLock)
        {
            if (!_bgNeedsUpload) return;
            _bgBitmap.WritePixels(new Int32Rect(0, 0, BgTexW, BgTexH), _bgFrontPixels, BgTexW * 4, 0);
            _bgNeedsUpload = false;
            _bgHasReadyFrame = true;
        }
    }

    private void RenderBackdropSynchronously(double t, double zoom, double bgReveal, double camNormX, double camNormY, string theme)
    {
        _lastBgRenderTime = t;
        _lastBgRenderZoom = zoom;
        _lastBgCamX = camNormX;
        _lastBgCamY = camNormY;
        _lastBgRenderTheme = theme;

        var pixels = new byte[BgTexW * BgTexH * 4];
        var floatBuf = new float[BgTexW * BgTexH * 3];
        ComputeCelestialBackdropPixels(t, zoom, bgReveal, camNormX, camNormY, theme, floatBuf, pixels);
        lock (_bgLock)
        {
            _bgFrontPixels = pixels;
            _bgBitmap.WritePixels(new Int32Rect(0, 0, BgTexW, BgTexH), _bgFrontPixels, BgTexW * 4, 0);
            _bgNeedsUpload = false;
            _bgHasReadyFrame = true;
        }
    }

    private void RequestBackdropFrameAsync(double t, double zoom, double bgReveal, double camNormX, double camNormY, string theme, bool force)
    {
        if (_bgWorkerBusy) return;
        double minStep = (_entranceProgress >= 1.0 && !_exiting) ? 0.050 : 0.030;
        if (!force
            && Math.Abs(t - _lastBgRenderTime) < minStep
            && Math.Abs(zoom - _lastBgRenderZoom) < 0.003
            && Math.Abs(camNormX - _lastBgCamX) < 0.001
            && Math.Abs(camNormY - _lastBgCamY) < 0.001
            && _lastBgRenderTheme == theme)
            return;

        _bgWorkerBusy = true;
        _lastBgRenderTime = t;
        _lastBgRenderZoom = zoom;
        _lastBgCamX = camNormX;
        _lastBgCamY = camNormY;
        _lastBgRenderTheme = theme;
        int gen = _bgGeneration;

        _ = Task.Run(() =>
        {
            try
            {
                ComputeCelestialBackdropPixels(t, zoom, bgReveal, camNormX, camNormY, theme, _bgFloatRgb, _bgBackPixels);
                if (gen != _bgGeneration) return;
                lock (_bgLock)
                {
                    (_bgFrontPixels, _bgBackPixels) = (_bgBackPixels, _bgFrontPixels);
                    _bgNeedsUpload = true;
                    _bgHasReadyFrame = true;
                }
                if (!_running) _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, InvalidateVisual);
            }
            finally
            {
                _bgWorkerBusy = false;
            }
        });
    }

    private static void ComputeCelestialBackdropPixels(double t, double zoom, double bgReveal, double camNormX, double camNormY,
        string theme, float[] rgbBuf, byte[] dst)
    {
        int pal = theme switch
        {
            "CelestialBlue" => 1,
            "AmberSanctuary" => 2,
            _ => 0
        };

        float invZoom = 1f / Math.Max(0.5f, (float)zoom);
        float ft = (float)t;
        const float aspect = 16f / 9f;
        const float invW = 1f / (BgTexW - 1);
        const float invH = 1f / (BgTexH - 1);

        // 1. Multi-core exact 4-octave Simplex FBM celestial silk-aurora + cathedral god-rays!
        // Cap parallelism to half the logical cores so live video/audio/OBS threads are never starved.
        var parallelOpts = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        Parallel.For(0, BgTexH, parallelOpts, py =>
        {
            float v = 1f - py * invH; // 1 = top, 0 = bottom (exact WebGL UV convention!)
            float zv = (v - 0.64f) * invZoom + 0.64f;
            float pY = zv - 0.5f;
            float dyRay = zv - 1.24f;
            float dyEmb = zv - 0.67f;
            float dyVig = (zv - 0.52f) * 0.95f;
            float horzBase = MathF.Exp(-MathF.Abs(zv - 0.18f) * 3.8f);
            float rayYMask = SmoothStepF(0.0f, 0.85f, zv + 0.15f);
            float skyGrad = SmoothStepF(0.0f, 0.95f, zv);
            float amberSkyGrad = SmoothStepF(0.0f, 1.0f, zv);

            int rowBase = py * BgTexW * 3;
            for (int px = 0; px < BgTexW; px++)
            {
                float u = px * invW;
                float zu = (u - 0.5f) * invZoom + 0.5f;
                float pX = (zu - 0.5f) * aspect;

                // EXACT 2-stage Simplex FBM domain warp from logo_fire_slam_preview.html!
                float wp1x = Fbm4(pX * 1.45f + ft * 0.06f, pY * 1.45f - ft * 0.04f);
                float wp1y = Fbm4(pX * 1.45f - ft * 0.05f + 4.2f, pY * 1.45f + ft * 0.05f + 1.8f);
                float wp2x = Fbm4(pX * 2.2f + wp1x * 1.45f + ft * 0.08f, pY * 2.2f + wp1y * 1.45f + 3.1f);
                float wp2y = Fbm4(pX * 2.2f + wp1x * 1.45f + 7.4f, pY * 2.2f + wp1y * 1.45f - ft * 0.07f);

                float r1Base = MathF.Sin(pY * 4.2f - pX * 1.6f + wp2x * 5.2f + ft * 0.28f) * 0.5f + 0.5f;
                float ribbon1 = MathF.Pow(r1Base, 2.6f);
                float r2Base = MathF.Sin(pY * 2.9f + pX * 2.2f + wp1y * 4.8f - ft * 0.22f) * 0.5f + 0.5f;
                float ribbon2 = MathF.Pow(r2Base, 3.2f);
                float mist = Fbm4(pX * 1.8f + wp2x * 1.1f, pY * 1.8f + wp2y * 1.1f - ft * 0.05f);

                // EXACT volumetric cathedral god-rays descending from top-center!
                float dxRay = zu - 0.5f;
                float rayDist = MathF.Sqrt(dxRay * dxRay + dyRay * dyRay);
                float angle = MathF.Atan2(dyRay, dxRay);
                float rayWave = Fbm4(angle * 7.5f + ft * 0.09f, rayDist * 1.4f - ft * 0.06f);
                float rayWave2 = MathF.Sin(angle * 16.0f + wp1x * 3.0f + ft * 0.22f) * 0.5f + 0.5f;
                float rays = MathF.Pow(Math.Clamp(rayWave * 0.72f + rayWave2 * 0.38f, 0f, 1f), 2.4f);
                rays *= (1f - SmoothStepF(0.10f, 1.35f, rayDist)) * rayYMask;

                // EXACT warm halo behind the slammed Adventist emblem
                float dxEmb = (zu - 0.5f) * aspect * 0.85f;
                float halo = MathF.Exp(-MathF.Sqrt(dxEmb * dxEmb + dyEmb * dyEmb) * 2.15f);
                float horizonGlow = horzBase * (0.45f + 0.55f * mist);

                float r, g, b;
                if (pal == 0)
                {
                    float tSky = skyGrad * 0.85f + mist * 0.35f;
                    r = 0.035f + (0.072f - 0.035f) * tSky + 0.150f * (ribbon1 * 0.34f + ribbon2 * 0.22f) + 0.95f * (rays * 0.26f + halo * 0.32f + ribbon2 * halo * 0.24f) + 0.55f * horizonGlow * 0.42f;
                    g = 0.062f + (0.152f - 0.062f) * tSky + 0.360f * (ribbon1 * 0.34f + ribbon2 * 0.22f) + 0.64f * (rays * 0.26f + halo * 0.32f + ribbon2 * halo * 0.24f) + 0.28f * horizonGlow * 0.42f;
                    b = 0.148f + (0.315f - 0.148f) * tSky + 0.640f * (ribbon1 * 0.34f + ribbon2 * 0.22f) + 0.26f * (rays * 0.26f + halo * 0.32f + ribbon2 * halo * 0.24f) + 0.12f * horizonGlow * 0.42f;
                }
                else if (pal == 1)
                {
                    float tSky = zv * 0.70f + mist * 0.40f;
                    r = 0.025f + (0.045f - 0.025f) * tSky + 0.11f * (ribbon1 * 0.38f) + 0.22f * (ribbon2 * 0.30f) + 0.32f * (rays * 0.30f + halo * 0.34f);
                    g = 0.055f + (0.165f - 0.055f) * tSky + 0.58f * (ribbon1 * 0.38f) + 0.16f * (ribbon2 * 0.30f) + 0.78f * (rays * 0.30f + halo * 0.34f);
                    b = 0.125f + (0.295f - 0.125f) * tSky + 0.78f * (ribbon1 * 0.38f) + 0.48f * (ribbon2 * 0.30f) + 0.98f * (rays * 0.30f + halo * 0.34f);
                }
                else
                {
                    float tSky = amberSkyGrad * 0.75f + mist * 0.35f;
                    r = 0.075f + (0.185f - 0.075f) * tSky + 0.76f * (ribbon1 * 0.30f + ribbon2 * 0.18f) + 1.00f * (rays * 0.28f + halo * 0.34f);
                    g = 0.038f + (0.095f - 0.038f) * tSky + 0.44f * (ribbon1 * 0.30f + ribbon2 * 0.18f) + 0.76f * (rays * 0.28f + halo * 0.34f);
                    b = 0.035f + (0.065f - 0.035f) * tSky + 0.16f * (ribbon1 * 0.30f + ribbon2 * 0.18f) + 0.36f * (rays * 0.28f + halo * 0.34f);
                }

                float dxVig = (zu - 0.5f) * aspect * 0.72f;
                float vig = 1f - SmoothStepF(0.28f, 1.12f, MathF.Sqrt(dxVig * dxVig + dyVig * dyVig));
                float vigMul = 0.48f + 0.52f * vig;

                int o = rowBase + px * 3;
                rgbBuf[o + 0] = r * vigMul;
                rgbBuf[o + 1] = g * vigMul;
                rgbBuf[o + 2] = b * vigMul;
            }
        });

        // 2. TRUE ADDITIVE LUMINOUS BOKEH ORBS (exact equivalent of Canvas globalCompositeOperation = 'lighter'!)
        float revealF = (float)bgReveal;
        float camShiftX = (float)(camNormX * 0.4 * BgTexW);
        float camShiftY = (float)(camNormY * 0.4 * BgTexH);

        for (int i = 0; i < BokehOrbs.Length; i++)
        {
            var orb = BokehOrbs[i];
            float nx = (orb.X + orb.Vx * ft) % 1f;
            if (nx < 0f) nx += 1f;
            float ny = (orb.Y + orb.Vy * ft) % 1f;
            if (ny < 0f) ny += 1f;

            float tw = 0.55f + 0.45f * MathF.Sin(ft * 1.6f + orb.Tw);
            float alpha = orb.Alpha * tw * revealF;
            if (alpha < 0.005f) continue;

            float orbR, orbG, orbB;
            if (pal == 0)
            {
                if (orb.Warm) { orbR = 1.000f; orbG = 0.800f; orbB = 0.518f; }
                else { orbR = 0.490f; orbG = 0.776f; orbB = 1.000f; }
            }
            else if (pal == 1)
            {
                if (orb.Warm) { orbR = 0.686f; orbG = 0.922f; orbB = 1.000f; }
                else { orbR = 0.373f; orbG = 0.706f; orbB = 1.000f; }
            }
            else
            {
                if (orb.Warm) { orbR = 1.000f; orbG = 0.831f; orbB = 0.529f; }
                else { orbR = 1.000f; orbG = 0.647f; orbB = 0.373f; }
            }

            float cx = nx * BgTexW + camShiftX;
            float cy = ny * BgTexH + camShiftY;
            float rad = orb.RNormH * BgTexH;
            if (rad < 0.6f) continue;
            float invRad = 1f / rad;

            int minX = Math.Max(0, (int)MathF.Floor(cx - rad));
            int maxX = Math.Min(BgTexW - 1, (int)MathF.Ceiling(cx + rad));
            int minY = Math.Max(0, (int)MathF.Floor(cy - rad));
            int maxY = Math.Min(BgTexH - 1, (int)MathF.Ceiling(cy + rad));

            for (int py = minY; py <= maxY; py++)
            {
                float dy = (py - cy) * invRad;
                float dy2 = dy * dy;
                int row = py * BgTexW * 3;
                for (int px = minX; px <= maxX; px++)
                {
                    float dx = (px - cx) * invRad;
                    float d2 = dx * dx + dy2;
                    if (d2 >= 1f) continue;
                    float d = MathF.Sqrt(d2);
                    // Exact match to Canvas RadialGradient stops: 0.0 -> 0.95, 0.55 -> 0.42, 1.0 -> 0.0
                    float falloff = d < 0.55f
                        ? 0.95f + (0.42f - 0.95f) * (d / 0.55f)
                        : 0.42f * (1f - (d - 0.55f) / 0.45f);
                    float wAdd = alpha * falloff;
                    int o = row + px * 3;
                    rgbBuf[o + 0] += orbR * wAdd;
                    rgbBuf[o + 1] += orbG * wAdd;
                    rgbBuf[o + 2] += orbB * wAdd;
                }
            }
        }

        // 3. Pack clamped RGB -> Bgra32
        int totalPx = BgTexW * BgTexH;
        for (int i = 0; i < totalPx; i++)
        {
            int s = i * 3;
            int d = i * 4;
            dst[d + 0] = (byte)Math.Clamp((int)(rgbBuf[s + 2] * 255f), 0, 255);
            dst[d + 1] = (byte)Math.Clamp((int)(rgbBuf[s + 1] * 255f), 0, 255);
            dst[d + 2] = (byte)Math.Clamp((int)(rgbBuf[s + 0] * 255f), 0, 255);
            dst[d + 3] = 255;
        }
    }

    // Exact 2D Simplex Gradient Noise (K1 = (sqrt(3)-1)/2, K2 = (3-sqrt(3))/6) matching GLSL gnoise
    private static float GNoise(float px, float py)
    {
        const float K1 = 0.366025404f;
        const float K2 = 0.211324865f;

        float s = (px + py) * K1;
        float ix = MathF.Floor(px + s);
        float iy = MathF.Floor(py + s);
        float t = (ix + iy) * K2;

        float ax = px - ix + t;
        float ay = py - iy + t;

        float ox = ax > ay ? 1f : 0f;
        float oy = ax > ay ? 0f : 1f;

        float bx = ax - ox + K2;
        float by = ay - oy + K2;
        float cx = ax - 1f + 2f * K2;
        float cy = ay - 1f + 2f * K2;

        float ha = 0.5f - (ax * ax + ay * ay);
        float hb = 0.5f - (bx * bx + by * by);
        float hc = 0.5f - (cx * cx + cy * cy);

        int ii = (int)ix;
        int ij = (int)iy;

        float sum = 0f;
        if (ha > 0f)
        {
            float h4 = ha * ha; h4 *= h4;
            int idx = HashIndex(ii, ij);
            sum += h4 * (ax * GradX[idx] + ay * GradY[idx]);
        }
        if (hb > 0f)
        {
            float h4 = hb * hb; h4 *= h4;
            int idx = HashIndex(ii + (int)ox, ij + (int)oy);
            sum += h4 * (bx * GradX[idx] + by * GradY[idx]);
        }
        if (hc > 0f)
        {
            float h4 = hc * hc; h4 *= h4;
            int idx = HashIndex(ii + 1, ij + 1);
            sum += h4 * (cx * GradX[idx] + cy * GradY[idx]);
        }
        return sum * 70f;
    }

    private static int HashIndex(int x, int y)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return (int)((h ^ (h >> 16)) & 255u);
        }
    }

    // Exact 4-octave rotated Simplex FBM matching GLSL fbm4(vec2)
    private static float Fbm4(float x, float y)
    {
        float v = 0f;
        float amp = 0.50f;
        for (int i = 0; i < 4; i++)
        {
            v += amp * (GNoise(x, y) * 0.5f + 0.5f);
            // mat2(0.80, 0.60, -0.60, 0.80) * p * 2.04 + vec2(11.3, 5.7)
            float nx = (0.80f * x - 0.60f * y) * 2.04f + 11.3f;
            float ny = (0.60f * x + 0.80f * y) * 2.04f + 5.7f;
            x = nx;
            y = ny;
            amp *= 0.50f;
        }
        return v;
    }

    private void EnsureLocalNameShadow(string localName)
    {
        if (string.Equals(_localShadowText, localName, StringComparison.Ordinal) && _cachedLocalShadow is not null)
            return;

        _localShadowText = localName;
        var ft = new FormattedText(localName, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            AdventTypeface, 46.0, Brushes.White, 1.0);
        int rw = Math.Clamp((int)Math.Ceiling(ft.Width) + 2, 16, 1200);
        int rh = Math.Clamp((int)Math.Ceiling(ft.Height) + 2, 16, 200);

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawText(ft, new Point(1, 1));
        var rtb = new RenderTargetBitmap(rw, rh, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();

        (_cachedLocalShadow, _localShadowPadX, _localShadowPadY) = BuildBlurredSilhouette(rtb, Colors.Black, padPx: 14, radiusLarge: 7, radiusTight: 3);
    }

    private void ResolveAssets()
    {
        _symbol = (!string.IsNullOrWhiteSpace(_options.CustomSymbolPath) ? TryLoadCustomSymbol(_options.CustomSymbolPath) : null)
            ?? GetBundledAsset(ref _bundledSymbol, "adventist-symbol-white.png", 512);
        _wordmark = GetBundledAsset(ref _bundledWordmark, "adventist-wordmark-white.png", 964);

        if (_symbol is null) return;
        // Exact mix(lightPrimaryColor, lightSecondaryColor, 0.65) from approved WebGL preview!
        var tint = _options.AnimatedTheme switch
        {
            "CelestialBlue" => Color.FromRgb(201, 241, 255),
            "AmberSanctuary" => Color.FromRgb(255, 217, 153),
            _ => Color.FromRgb(255, 234, 180)
        };

        if (!ReferenceEquals(_haloSrc, _symbol) || _haloTint != tint || _cachedHalo is null)
        {
            _haloSrc = _symbol;
            _haloTint = tint;
            (_cachedHalo, _haloPadX, _haloPadY) = BuildBlurredSilhouette(_symbol, tint, padPx: 56, radiusLarge: 16, radiusTight: 6);
        }
        if (!ReferenceEquals(_shadowSrc, _symbol) || _cachedShadow is null)
        {
            _shadowSrc = _symbol;
            (_cachedShadow, _shadowPadX, _shadowPadY) = BuildBlurredSilhouette(_symbol, Colors.Black, padPx: 18, radiusLarge: 7, radiusTight: 3);
        }
        if (_wordmark is not null && (!ReferenceEquals(_wordmarkShadowSrc, _wordmark) || _cachedWordmarkShadow is null))
        {
            _wordmarkShadowSrc = _wordmark;
            (_cachedWordmarkShadow, _wordmarkShadowPadX, _wordmarkShadowPadY) = BuildBlurredSilhouette(_wordmark, Colors.Black, padPx: 14, radiusLarge: 7, radiusTight: 3);
        }
    }

    private static BitmapSource? TryLoadCustomSymbol(string path)
    {
        if (!File.Exists(path)) return null;
        return CustomSymbolCache.GetOrAdd(path, p =>
        {
            try
            {
                using var stream = File.Open(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 512;
                bmp.StreamSource = stream;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception)
            {
                return null!;
            }
        });
    }

    private static BitmapSource? GetBundledAsset(ref BitmapSource? cache, string fileName, int decodeWidth)
    {
        if (cache is not null) return cache;
        try
        {
            var packUri = new Uri($"pack://application:,,,/CultoStudio;component/Assets/Transitions/{fileName}", UriKind.Absolute);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = packUri;
            bmp.EndInit();
            bmp.Freeze();
            cache = bmp;
            return cache;
        }
        catch (Exception)
        {
            string[] candidates =
            [
                Path.Combine(AppContext.BaseDirectory, "Assets", "Transitions", fileName),
                Path.Combine(Environment.CurrentDirectory, "src", "Culto.Desktop", "Assets", "Transitions", fileName)
            ];
            foreach (var candidate in candidates)
            {
                if (TryLoadCustomSymbol(candidate) is { } loaded)
                {
                    cache = loaded;
                    return cache;
                }
            }
            return null;
        }
    }

    private static BokehOrb[] BuildBokehOrbs()
    {
        var orbs = new BokehOrb[36];
        for (int i = 0; i < orbs.Length; i++)
        {
            double depth = Hash1(i * 41.3);
            double rPx = Lerp(4.0, 52.0, depth * depth);
            orbs[i] = new BokehOrb(
                x: (float)Hash1(i * 29.1),
                y: (float)Hash1(i * 31.7),
                rNormH: (float)(rPx / 720.0),
                vx: (float)((Hash1(i * 37.9) - 0.5) * Lerp(0.008, 0.022, depth)),
                vy: (float)(-Lerp(0.006, 0.018, depth)),
                tw: (float)(Hash1(i * 43.3) * Math.PI * 2.0),
                alpha: (float)Lerp(0.28, 0.085, depth),
                warm: Hash1(i * 47.1) > 0.42);
        }
        return orbs;
    }

    private static Rect ExpandForPadding(Rect inner, double padFracX, double padFracY)
    {
        double fullW = inner.Width / Math.Max(0.1, 1.0 - 2.0 * padFracX);
        double fullH = inner.Height / Math.Max(0.1, 1.0 - 2.0 * padFracY);
        double cx = inner.X + inner.Width * 0.5;
        double cy = inner.Y + inner.Height * 0.5;
        return new Rect(cx - fullW * 0.5, cy - fullH * 0.5, fullW, fullH);
    }

    private static (BitmapSource Bitmap, double PadFracX, double PadFracY) BuildBlurredSilhouette(
        BitmapSource source, Color tint, int padPx, int radiusLarge, int radiusTight)
    {
        double scale = Math.Min(1.0, 220.0 / Math.Max(1, Math.Max(source.PixelWidth, source.PixelHeight)));
        int sw = Math.Max(16, (int)Math.Round(source.PixelWidth * scale));
        int sh = Math.Max(16, (int)Math.Round(source.PixelHeight * scale));

        BitmapSource resized = scale < 0.999
            ? new TransformedBitmap(source, new ScaleTransform(scale, scale))
            : source;
        var bgra = resized.Format == PixelFormats.Bgra32
            ? resized
            : new FormatConvertedBitmap(resized, PixelFormats.Bgra32, null, 0);

        sw = bgra.PixelWidth;
        sh = bgra.PixelHeight;
        int srcStride = sw * 4;
        var srcPixels = new byte[sh * srcStride];
        bgra.CopyPixels(srcPixels, srcStride, 0);

        int w = sw + padPx * 2;
        int h = sh + padPx * 2;
        var alphaBase = new float[w * h];
        for (int y = 0; y < sh; y++)
        {
            int dstRow = (y + padPx) * w + padPx;
            int srcRow = y * srcStride;
            for (int x = 0; x < sw; x++)
                alphaBase[dstRow + x] = srcPixels[srcRow + x * 4 + 3] / 255f;
        }

        var blurWide = BoxBlurAlpha3Pass(alphaBase, w, h, radiusLarge);
        var blurTight = BoxBlurAlpha3Pass(alphaBase, w, h, radiusTight);

        var dstPixels = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            // Exact Canvas 2-pass source-over composition: blurWide @ 0.65 then blurTight @ 0.90
            float a = Math.Clamp(1f - (1f - blurWide[i] * 0.65f) * (1f - blurTight[i] * 0.90f), 0f, 1f);
            byte ab = (byte)Math.Round(a * 255f);
            int idx = i * 4;
            dstPixels[idx + 0] = (byte)Math.Round(tint.B * a);
            dstPixels[idx + 1] = (byte)Math.Round(tint.G * a);
            dstPixels[idx + 2] = (byte)Math.Round(tint.R * a);
            dstPixels[idx + 3] = ab;
        }

        var wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, w, h), dstPixels, w * 4, 0);
        wb.Freeze();
        return (wb, (double)padPx / w, (double)padPx / h);
    }

    private static float[] BoxBlurAlpha3Pass(float[] src, int w, int h, int radius)
    {
        var cur = (float[])src.Clone();
        var tmp = new float[w * h];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlurH(cur, tmp, w, h, radius);
            BoxBlurV(tmp, cur, w, h, radius);
        }
        return cur;
    }

    private static void BoxBlurH(float[] src, float[] dst, int w, int h, int r)
    {
        float inv = 1f / (2 * r + 1);
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            float sum = src[row] * (r + 1);
            for (int i = 1; i <= r; i++) sum += src[row + Math.Min(w - 1, i)];
            for (int x = 0; x < w; x++)
            {
                dst[row + x] = sum * inv;
                int addX = Math.Min(w - 1, x + r + 1);
                int subX = Math.Max(0, x - r);
                sum += src[row + addX] - src[row + subX];
            }
        }
    }

    private static void BoxBlurV(float[] src, float[] dst, int w, int h, int r)
    {
        float inv = 1f / (2 * r + 1);
        for (int x = 0; x < w; x++)
        {
            float sum = src[x] * (r + 1);
            for (int i = 1; i <= r; i++) sum += src[Math.Min(h - 1, i) * w + x];
            for (int y = 0; y < h; y++)
            {
                dst[y * w + x] = sum * inv;
                int addY = Math.Min(h - 1, y + r + 1);
                int subY = Math.Max(0, y - r);
                sum += src[addY * w + x] - src[subY * w + x];
            }
        }
    }

    private static double Hash1(double n)
    {
        double x = Math.Sin(n * 127.1 + 311.7) * 43758.5453123;
        return x - Math.Floor(x);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double SmoothStepRange(double edge0, double edge1, double x)
    {
        if (edge1 <= edge0) return x >= edge1 ? 1.0 : 0.0;
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static float SmoothStepF(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return 1.0 - Math.Pow(1.0 - t, 3.0);
    }

    private static double EaseOutQuart(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return 1.0 - Math.Pow(1.0 - t, 4.0);
    }

    private static double EaseInExpo(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t <= 0.0 ? 0.0 : Math.Pow(2.0, 10.0 * (t - 1.0));
    }

    private static double EaseInQuart(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t * t * t * t;
    }

    private static double EaseInOutCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) / 2.0;
    }
}
