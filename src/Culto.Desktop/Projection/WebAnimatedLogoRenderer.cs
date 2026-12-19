using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CefSharp;
using CefSharp.Handler;
using CefSharp.Wpf;
using Culto.Core;
using Culto.Desktop.Services;
using Culto.Extensibility;

namespace Culto.Desktop.Projection;

/// <summary>
/// Transparent 60 FPS Chromium-backed renderer for user-created HTML/CSS/JS animated logo packages (.cultopack).
/// Bundled or custom MP3/WAV audio is decoded in-memory and played natively through CathedralAudioOutput
/// for click-free startup, raised-cosine fade-in, and smooth dry or Cathedral reverb fade-out tails.
/// </summary>
public sealed class WebAnimatedLogoRenderer : IAnimatedLogoRenderer
{
    private readonly CultoPackageManifest _manifest;
    private readonly string _entryHtmlPath;
    private readonly string _packageDirectory;
    private readonly Viewbox _host;
    private readonly VSyncFrameLoop _timer;
    private readonly Stopwatch _clock = new();
    private readonly Stopwatch _loadClock = new();
    private ChromiumWebBrowser? _browser;
    private CathedralAudioOutput? _nativeAudio;
    private readonly object _audioGate = new();
    private int _audioStartGeneration;
    private LogoPlaybackOptions _options = new();
    private bool _disposed;
    private bool _loaded;
    private bool _ready;
    private bool _nativeRafSupported;
    private bool _nativeRafActive;
    private bool _pendingSettledPlay;
    private bool _running;
    private bool _exiting;
    private bool _externalEntranceSync;
    private bool _externalExitSync;
    private bool _pendingEntranceStart;
    private volatile bool _audioMuted = true;
    private volatile int _audioVolume = 85;
    private int _renderWidth = 1280, _renderHeight = 720;
    private const int VisualStartAudioPreRollMilliseconds = 80;
    private DispatcherTimer? _visualStartTimer;
    private double _entranceProgress = 1.0;
    private double _exitProgress;
    private double _liveTimeSeconds;
    private double _lastTickElapsed;
    public int PaintCount { get; private set; }
    public string? LastError { get; private set; }
    public string? LastConsoleMessage { get; private set; }

    public bool IsReady => _disposed || _browser is null || _ready || (_loadClock.IsRunning && _loadClock.ElapsedMilliseconds >= 4000);

    private double EffectiveNativeGain => _audioMuted || _audioVolume <= 0 ? 0.0 : Math.Pow(_audioVolume / 100d, 3);

    public void SetAudioState(bool muted, int volume)
    {
        int clampedVolume = Math.Clamp(volume, 0, 100);
        bool changed = _audioMuted != muted || _audioVolume != clampedVolume;
        _audioMuted = muted;
        _audioVolume = clampedVolume;
        var gain = EffectiveNativeGain;
        lock (_audioGate)
        {
            if (_nativeAudio is { } audio)
            {
                audio.SetMasterGain(gain);
                if (!audio.HasTail) audio.SetGain(gain);
            }
        }
        if (_loaded && changed) PushConfig();
    }

    internal void BeginAudioFadeOut(TransitionOptions options)
    {
        lock (_audioGate)
        {
            if (_nativeAudio is not { } audio || audio.HasTail || !audio.HasMemoryAudioRemaining) return;
            var gain = EffectiveNativeGain;
            if (gain <= 0.0001)
            {
                Interlocked.Increment(ref _audioStartGeneration);
                _nativeAudio = null;
                try { audio.Dispose(); } catch { }
                return;
            }
            bool useCathedral = string.Equals(options.AudioFadeEffect, "Cathedral", StringComparison.OrdinalIgnoreCase)
                && options.CathedralIntensityPercent > 0;
            int fadeMs = Math.Clamp(Math.Max(options.AudioFadeOutMilliseconds, 450), 250, 4000);
            int tailMs = useCathedral ? options.CathedralTailMilliseconds : 120;
            int intensity = useCathedral ? options.CathedralIntensityPercent : 0;
            audio.SetMasterGain(gain);
            audio.SetGain(gain);
            audio.BeginAutoFadeOut(fadeMs, tailMs, intensity);
        }
    }

    internal CathedralAudioOutput? DetachAudioTail()
    {
        lock (_audioGate)
        {
            if (_nativeAudio is not { HasTail: true } tail) return null;
            _nativeAudio = null;
            // Memory-buffered CathedralAudioOutput keeps its PCM array in RAM and fades out cleanly on its own.
            return tail;
        }
    }

    public void SetRenderSize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        _renderWidth = Math.Clamp(width, 640, 1920);
        _renderHeight = Math.Clamp(height, 360, 1080);
    }

    public void BeginEntrancePlayback()
    {
        if (_disposed) return;
        CancelVisualStartDelay();
        _exiting = false;
        _entranceProgress = 0.0;
        _exitProgress = 0.0;
        _liveTimeSeconds = 0.0;
        _clock.Restart();
        _lastTickElapsed = 0;
        _pendingEntranceStart = !_loaded;
        _pendingSettledPlay = false;
        bool hasEntranceAudio = !_audioMuted && _audioVolume > 0 && ResolveActiveAudioPath() is not null;
        StartNativeEntranceAudio();
        if (_loaded)
        {
            PushConfig();
            if (hasEntranceAudio)
            {
                var timer = new DispatcherTimer(DispatcherPriority.Send, _host.Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(VisualStartAudioPreRollMilliseconds)
                };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    if (ReferenceEquals(_visualStartTimer, timer)) _visualStartTimer = null;
                    if (_disposed || !_running || _exiting) return;
                    PushStartEntrance();
                    if (!_nativeRafSupported) PushFrame();
                };
                _visualStartTimer = timer;
                timer.Start();
            }
            else
            {
                PushStartEntrance();
                if (!_nativeRafSupported) PushFrame();
            }
        }
    }

    private void CancelVisualStartDelay()
    {
        var timer = _visualStartTimer;
        _visualStartTimer = null;
        timer?.Stop();
    }

    public FrameworkElement Visual => _host;
    public bool IsAnimating => _running;
    public bool IsExiting => _exiting;
    public bool IsAutoPaused => false;

    public WebAnimatedLogoRenderer(CultoPackageManifest manifest, string entryHtmlPath)
    {
        _manifest = manifest.Normalize();
        _entryHtmlPath = entryHtmlPath;
        _packageDirectory = Path.GetDirectoryName(entryHtmlPath) ?? "";
        _host = new Viewbox
        {
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        RenderOptions.SetBitmapScalingMode(_host, BitmapScalingMode.Linear);
        _timer = new VSyncFrameLoop(OnTick);
    }

    public void Configure(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        PrewarmNativeAudio();
        EnsureBrowser();
        PushConfig();
    }

    internal void Prewarm(LogoPlaybackOptions options)
    {
        if (_disposed) return;
        CancelVisualStartDelay();
        _options = (options ?? new()).Normalize();
        _timer.Stop();
        _clock.Stop();
        _running = false;
        _exiting = false;
        _externalEntranceSync = false;
        _externalExitSync = false;
        _pendingEntranceStart = false;
        _pendingSettledPlay = false;
        _nativeRafActive = false;
        PrewarmNativeAudio();
        EnsureBrowser();
        if (_loaded)
        {
            PushConfig();
            PushStop();
        }
    }

    public void StartEntrance(LogoPlaybackOptions options, bool externalProgressSync = false)
    {
        CancelVisualStartDelay();
        _options = (options ?? new()).Normalize();
        PrewarmNativeAudio();
        EnsureBrowser();
        _exiting = false;
        _externalExitSync = false;
        _externalEntranceSync = externalProgressSync;
        _entranceProgress = 0.0;
        _exitProgress = 0.0;
        _liveTimeSeconds = 0.0;
        _running = true;
        _clock.Restart();
        _lastTickElapsed = 0;
        _pendingEntranceStart = !externalProgressSync && !_loaded;
        _pendingSettledPlay = false;
        _nativeRafActive = false;
        PushConfig();
        if (!externalProgressSync)
        {
            StartNativeEntranceAudio();
            if (_loaded) PushStartEntrance();
        }
        if (!_nativeRafActive)
        {
            PushFrame();
            _timer.Start();
        }
    }

    public void ShowSettled(LogoPlaybackOptions options)
    {
        CancelVisualStartDelay();
        _options = (options ?? new()).Normalize();
        DisposeNativeAudio();
        EnsureBrowser();
        _exiting = false;
        _externalEntranceSync = false;
        _externalExitSync = false;
        _pendingEntranceStart = false;
        _pendingSettledPlay = !_loaded;
        _entranceProgress = 1.0;
        _exitProgress = 0.0;
        _liveTimeSeconds = 0.0;
        _running = true;
        _clock.Restart();
        _lastTickElapsed = 0;
        PushConfig();
        if (_loaded) PushShowSettled();
        if (!_nativeRafActive)
        {
            PushFrame();
            _timer.Start();
        }
    }

    public void SyncEntranceProgress(double progress)
    {
        _entranceProgress = Math.Clamp(progress, 0.0, 1.0);
        if (!_nativeRafActive) PushFrame();
    }

    public void CompleteEntranceToLive()
    {
        _externalEntranceSync = false;
        _entranceProgress = 1.0;
        if (!_nativeRafActive) PushFrame();
    }

    public void StartExit(LogoPlaybackOptions? options = null, bool externalProgressSync = false)
    {
        CancelVisualStartDelay();
        if (options is not null) _options = options.Normalize();
        EnsureBrowser();
        _exiting = true;
        _externalExitSync = externalProgressSync;
        _exitProgress = 0.0;
        _running = true;
        _clock.Restart();
        _lastTickElapsed = 0;
        if (_loaded && _nativeRafSupported)
        {
            PushStartExit();
            if (!_externalExitSync) _timer.Start();
        }
        else
        {
            _nativeRafActive = false;
            PushFrame();
            _timer.Start();
        }
    }

    public void SyncExitProgress(double progress)
    {
        _exitProgress = Math.Clamp(progress, 0.0, 1.0);
        if (!_nativeRafActive) PushFrame();
    }

    public void SeekForCapture(LogoPlaybackOptions options, double progress, double liveTimeSeconds)
    {
        _options = (options ?? new()).Normalize();
        EnsureBrowser();
        _timer.Stop();
        _running = false;
        _exiting = false;
        _nativeRafActive = false;
        _entranceProgress = Math.Clamp(progress, 0.0, 1.0);
        _liveTimeSeconds = Math.Max(0.0, liveTimeSeconds);
        PushConfig();
        PushFrame();
    }

    public void SeekExitForCapture(LogoPlaybackOptions options, double exitProgress, double liveTimeSeconds = 4.2)
    {
        _options = (options ?? new()).Normalize();
        EnsureBrowser();
        _timer.Stop();
        _running = false;
        _exiting = true;
        _nativeRafActive = false;
        _exitProgress = Math.Clamp(exitProgress, 0.0, 1.0);
        _liveTimeSeconds = Math.Max(0.0, liveTimeSeconds);
        PushConfig();
        PushFrame();
    }

    public void Stop()
    {
        CancelVisualStartDelay();
        _timer.Stop();
        _clock.Stop();
        _running = false;
        _exiting = false;
        _nativeRafActive = false;
        _pendingEntranceStart = false;
        _pendingSettledPlay = false;
        bool hasTail;
        lock (_audioGate) hasTail = _nativeAudio is { HasTail: true };
        if (!hasTail) DisposeNativeAudio();
        PushStop();
    }

    public (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransform(LogoPlaybackOptions options, double progress) =>
        ComputeOutgoingTransformFor(_manifest, progress);

    public (double IncomingOpacity, double IncomingScale) ComputeIncomingTransformOnExit(LogoPlaybackOptions options, double exitProgress) =>
        ComputeIncomingTransformOnExitFor(_manifest, exitProgress);

    public static (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransformFor(CultoPackageManifest manifest, double progress)
    {
        double p = Math.Clamp(progress, 0.0, 1.0);
        double fade = SmoothStep(manifest.OutgoingFadeStart, manifest.OutgoingFadeEnd, p);
        return (1.0 - fade, 1.0 + fade * 0.015);
    }

    public static (double IncomingOpacity, double IncomingScale) ComputeIncomingTransformOnExitFor(CultoPackageManifest manifest, double exitProgress)
    {
        double e = Math.Clamp(exitProgress, 0.0, 1.0);
        double rev = SmoothStep(manifest.IncomingRevealStart, manifest.IncomingRevealEnd, e);
        return (rev, 1.02 - rev * 0.02);
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / Math.Max(1e-6, edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private string? ResolveActiveAudioPath()
    {
        var playMode = _options.GetExtensionSetting("playMode", "once").Trim().ToLowerInvariant();
        bool isLogoOnly = _options.PhraseMorphSkipPhrase || playMode == "logoonly";
        bool wantsFull = !string.Equals(_options.GetExtensionSetting("audioFull", "true"), "false", StringComparison.OrdinalIgnoreCase);
        bool wantsLogoOnly = string.Equals(_options.GetExtensionSetting("audioLogoOnly", "false"), "true", StringComparison.OrdinalIgnoreCase);
        bool wantsAudio = isLogoOnly ? wantsLogoOnly : wantsFull;
        if (!wantsAudio) return null;

        // 1) Custom user MP3/WAV picker option (if configured and file exists)
        foreach (var opt in _manifest.Options)
        {
            if (string.Equals(opt.Type, "audio", StringComparison.OrdinalIgnoreCase))
            {
                var custom = _options.GetExtensionSetting(opt.Key);
                if (!string.IsNullOrWhiteSpace(custom)
                    && Path.GetExtension(custom).ToLowerInvariant() is ".mp3" or ".wav" or ".ogg" or ".flac" or ".m4a"
                    && File.Exists(custom))
                    return custom;
            }
        }

        // 2) Bundled manifest audio (fullAudio / logoOnlyAudio)
        var rel = isLogoOnly ? _manifest.LogoOnlyAudio : _manifest.FullAudio;
        if (string.IsNullOrWhiteSpace(rel) || string.IsNullOrWhiteSpace(_packageDirectory)) return null;
        var root = Path.GetFullPath(_packageDirectory);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        return File.Exists(candidate) ? candidate : null;
    }

    private int ResolveAudioFadeInMilliseconds()
    {
        var raw = _options.GetExtensionSetting("audioFadeInMs", "");
        int ms = int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Clamp(parsed, 0, 5000)
            : LogoAudioDecoder.DefaultFadeInMilliseconds;
        var playMode = _options.GetExtensionSetting("playMode", "once").Trim().ToLowerInvariant();
        bool isLogoOnly = _options.PhraseMorphSkipPhrase || playMode == "logoonly";
        return isLogoOnly ? Math.Min(ms, 1200) : ms;
    }

    private void PrewarmNativeAudio()
    {
        int fadeInMs = ResolveAudioFadeInMilliseconds();
        var path = ResolveActiveAudioPath();
        if (path is not null) LogoAudioDecoder.PreloadAsync(path, fadeInMs);
        PrewarmManifestRelativeAudio(_manifest.FullAudio, fadeInMs);
        PrewarmManifestRelativeAudio(_manifest.LogoOnlyAudio, Math.Min(fadeInMs, 1200));
    }

    private void PrewarmManifestRelativeAudio(string? rel, int fadeInMs)
    {
        if (string.IsNullOrWhiteSpace(rel) || string.IsNullOrWhiteSpace(_packageDirectory)) return;
        try
        {
            var root = Path.GetFullPath(_packageDirectory);
            if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
            var candidate = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(candidate))
                LogoAudioDecoder.PreloadAsync(candidate, fadeInMs);
        }
        catch { }
    }

    private void StartNativeEntranceAudio()
    {
        int generation = Interlocked.Increment(ref _audioStartGeneration);
        DisposeNativeAudioInstance();
        if (_disposed || _audioMuted || _audioVolume <= 0) return;
        var path = ResolveActiveAudioPath();
        if (path is null) return;
        int fadeInMs = ResolveAudioFadeInMilliseconds();
        double gain = EffectiveNativeGain;

        _ = Task.Run(() =>
        {
            if (_disposed || Volatile.Read(ref _audioStartGeneration) != generation) return;
            var pcm = LogoAudioDecoder.TryDecode(path, fadeInMs);
            if (pcm is null || pcm.Length == 0) return;
            if (_disposed || Volatile.Read(ref _audioStartGeneration) != generation) return;

            CathedralAudioOutput? audio = null;
            try
            {
                audio = new CathedralAudioOutput();
                audio.SetMasterGain(gain);
                audio.SetGain(gain);
                audio.StartMemoryBuffer(pcm);
                lock (_audioGate)
                {
                    if (_disposed || Volatile.Read(ref _audioStartGeneration) != generation)
                    {
                        audio.Dispose();
                        return;
                    }
                    var currentGain = EffectiveNativeGain;
                    audio.SetMasterGain(currentGain);
                    audio.SetGain(currentGain);
                    _nativeAudio?.Dispose();
                    _nativeAudio = audio;
                }
            }
            catch (Exception ex)
            {
                try { audio?.Dispose(); } catch { }
                LastError = "LogoAudio: " + ex.Message;
            }
        });
    }

    private void DisposeNativeAudio()
    {
        Interlocked.Increment(ref _audioStartGeneration);
        DisposeNativeAudioInstance();
    }

    private void DisposeNativeAudioInstance()
    {
        CathedralAudioOutput? audio;
        lock (_audioGate)
        {
            audio = _nativeAudio;
            _nativeAudio = null;
        }
        try { audio?.Dispose(); } catch { }
    }

    private void EnsureBrowser()
    {
        if (_disposed || _browser is not null || !File.Exists(_entryHtmlPath)) return;
        try
        {
            InitializeBrowserCore();
        }
        catch (Exception ex)
        {
            LastError = ex.ToString();
            // Keep host cleanly empty if Chromium runtime cannot initialize in headless test environments
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void InitializeBrowserCore()
    {
        BrowserSourceRuntime.EnsureInitialized();
        _loadClock.Restart();
        _loaded = false;
        _ready = false;
        var uri = new Uri(_entryHtmlPath).AbsoluteUri;
        var browser = new ChromiumWebBrowser
        {
            Width = _renderWidth,
            Height = _renderHeight,
            Background = Brushes.Transparent,
            Focusable = false,
            BrowserSettings = new BrowserSettings { BackgroundColor = 0, WindowlessFrameRate = 60 },
            DownloadHandler = new LogoDownloadHandler(),
            JsDialogHandler = new LogoDialogHandler(),
            LifeSpanHandler = new LogoLifeSpanHandler(),
            RequestHandler = new LogoRequestHandler(_packageDirectory, () => _options.CustomSymbolPath),
            Address = uri
        };
        browser.IsBrowserInitializedChanged += (_, _) =>
        {
            if (_disposed || !ReferenceEquals(browser, _browser)) return;
            try
            {
                // Keep Chromium permanently muted: native CathedralAudioOutput handles all audio cleanly.
                if (browser.IsBrowserInitialized)
                    browser.GetBrowser().GetHost().SetAudioMuted(true);
            }
            catch { }
        };
        browser.LoadError += (_, args) =>
        {
            if (args.Frame.IsMain) LastError = $"LoadError {args.ErrorCode}: {args.ErrorText} ({args.FailedUrl})";
        };
        browser.ConsoleMessage += (_, args) =>
        {
            LastConsoleMessage = $"{args.Level}: {args.Message} (line {args.Line})";
        };
        browser.Paint += (_, args) =>
        {
            if (args.IsPopup || _disposed || !ReferenceEquals(browser, _browser)) return;
            PaintCount++;
            if (_loaded && !_ready) _ready = true;
        };
        browser.FrameLoadEnd += async (_, args) =>
        {
            if (!args.Frame.IsMain || _disposed) return;
            bool supportsRaf = false;
            try
            {
                var res = await args.Frame.EvaluateScriptAsync("Boolean(window.CultoLogo && window.CultoLogo.supportsNativeRaf)");
                supportsRaf = res.Success && res.Result is bool b && b;
            }
            catch { }
            _ = _host.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed || !ReferenceEquals(browser, _browser)) return;
                _loaded = true;
                _nativeRafSupported = supportsRaf;
                PushConfig();
                if (_pendingEntranceStart)
                {
                    _pendingEntranceStart = false;
                    PushStartEntrance();
                }
                else if (_pendingSettledPlay)
                {
                    _pendingSettledPlay = false;
                    PushShowSettled();
                }
                else if (_running)
                {
                    if (!_nativeRafActive) PushFrame();
                }
                else
                {
                    PushStop();
                }
                try
                {
                    if (browser.IsBrowserInitialized)
                        browser.GetBrowser().GetHost().Invalidate(PaintElementType.View);
                }
                catch { }
                // Fallback readiness in case the transparent frame-0 produces no dirty paint rect
                var fallback = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                fallback.Tick += (_, _) =>
                {
                    fallback.Stop();
                    if (!_disposed && ReferenceEquals(browser, _browser))
                        _ready = true;
                };
                fallback.Start();
            }));
        };
        _browser = browser;
        _host.Child = browser;
    }

    private void OnTick()
    {
        if (_disposed || !_running) return;
        double elapsed = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(elapsed - _lastTickElapsed, 0.0, 0.1);
        _lastTickElapsed = elapsed;
        if (_exiting)
        {
            if (!_externalExitSync)
                _exitProgress = Math.Clamp(elapsed / Math.Max(0.4, _options.ExitMilliseconds / 1000.0), 0.0, 1.0);
            _liveTimeSeconds += dt;
            if (!_nativeRafActive) PushFrame();
            if (!_externalExitSync && _exitProgress >= 1.0)
                Stop();
            return;
        }

        if (_nativeRafActive)
        {
            _timer.Stop();
            return;
        }
        _liveTimeSeconds = elapsed;
        if (!_externalEntranceSync && _entranceProgress < 1.0)
            _entranceProgress = Math.Clamp(elapsed / Math.Max(0.4, _options.EffectiveEntranceMilliseconds / 1000.0), 0.0, 1.0);
        PushFrame();
    }

    private void PushConfig()
    {
        if (_disposed || !_loaded || _browser is null || !_browser.CanExecuteJavascriptInMainFrame) return;
        string? customLogoUri = null;
        if (!string.IsNullOrWhiteSpace(_options.CustomSymbolPath) && File.Exists(_options.CustomSymbolPath))
        {
            try { customLogoUri = new Uri(_options.CustomSymbolPath).AbsoluteUri; } catch { }
        }
        var defaultTheme = _manifest.Themes.Count > 0 ? _manifest.Themes[0].Id : "default";
        var payload = JsonSerializer.Serialize(new
        {
            churchName = _options.ChurchName,
            showText = _options.ShowChurchText,
            theme = _options.GetExtensionSetting("theme", defaultTheme),
            customLogoUrl = customLogoUri,
            entranceMs = _options.EffectiveEntranceMilliseconds,
            exitMs = _options.ExitMilliseconds,
            skipPhrase = _options.PhraseMorphSkipPhrase,
            muted = true,
            nativeAudio = true,
            volume = 0.0,
            @params = _options.ExtensionSettings ?? []
        });
        _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.configure==='function')window.CultoLogo.configure({payload});");
    }

    private void PushStartEntrance()
    {
        if (_disposed || !_loaded || _browser is null || !_browser.CanExecuteJavascriptInMainFrame) return;
        var skip = _options.PhraseMorphSkipPhrase ? "true" : "false";
        int durMs = Math.Max(400, _options.EffectiveEntranceMilliseconds);
        if (_nativeRafSupported)
        {
            _nativeRafActive = true;
            _timer.Stop();
            _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.playEntrance==='function')window.CultoLogo.playEntrance({durMs},{skip});");
        }
        else
        {
            _nativeRafActive = false;
            _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.onStartEntrance==='function')window.CultoLogo.onStartEntrance({skip});");
        }
    }

    private void PushShowSettled()
    {
        if (_disposed || !_loaded || _browser is null || !_browser.CanExecuteJavascriptInMainFrame) return;
        if (_nativeRafSupported)
        {
            _nativeRafActive = true;
            _timer.Stop();
            _browser.ExecuteScriptAsync("if(window.CultoLogo&&typeof window.CultoLogo.playSettled==='function')window.CultoLogo.playSettled();");
        }
        else
        {
            _nativeRafActive = false;
            PushStop();
        }
    }

    private void PushStartExit()
    {
        if (_disposed || !_loaded || _browser is null || !_browser.CanExecuteJavascriptInMainFrame) return;
        int exitMs = Math.Max(300, _options.ExitMilliseconds);
        if (_nativeRafSupported)
        {
            _nativeRafActive = true;
            if (_externalExitSync) _timer.Stop();
            _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.playExit==='function')window.CultoLogo.playExit({exitMs});");
        }
    }

    private void PushStop()
    {
        if (_disposed || !_loaded || _browser is null || !_browser.CanExecuteJavascriptInMainFrame) return;
        _browser.ExecuteScriptAsync("if(window.CultoLogo&&typeof window.CultoLogo.onStop==='function')window.CultoLogo.onStop();");
    }

    private void PushFrame()
    {
        if (_disposed || !_loaded || _browser is null || !_browser.CanExecuteJavascriptInMainFrame) return;
        var inv = CultureInfo.InvariantCulture;
        if (_exiting)
        {
            _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.onExit==='function')window.CultoLogo.onExit({_exitProgress.ToString("0.####", inv)},{_liveTimeSeconds.ToString("0.####", inv)});");
        }
        else if (_entranceProgress < 0.999)
        {
            _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.onEnter==='function')window.CultoLogo.onEnter({_entranceProgress.ToString("0.####", inv)},{_liveTimeSeconds.ToString("0.####", inv)});");
        }
        else
        {
            _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.onTick==='function')window.CultoLogo.onTick({_liveTimeSeconds.ToString("0.####", inv)});");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        DisposeNativeAudio();
        var b = _browser;
        _browser = null;
        _host.Child = null;
        try { b?.Dispose(); } catch { }
    }

    private sealed class LogoDownloadHandler : DownloadHandler
    {
        protected override bool CanDownload(IWebBrowser chromiumWebBrowser, IBrowser browser, string url, string requestMethod) => false;
    }

    private sealed class LogoDialogHandler : JsDialogHandler
    {
        protected override bool OnJSDialog(IWebBrowser chromiumWebBrowser, IBrowser browser, string originUrl, CefJsDialogType dialogType, string messageText, string defaultPromptText, IJsDialogCallback callback, ref bool suppressMessage)
        { suppressMessage = true; return false; }

        protected override bool OnBeforeUnloadDialog(IWebBrowser chromiumWebBrowser, IBrowser browser, string messageText, bool isReload, IJsDialogCallback callback)
        { callback.Continue(true); return true; }
    }

    private sealed class LogoLifeSpanHandler : LifeSpanHandler
    {
        protected override bool OnBeforePopup(IWebBrowser chromiumWebBrowser, IBrowser browser, IFrame frame, string targetUrl, string targetFrameName, WindowOpenDisposition targetDisposition, bool userGesture, IPopupFeatures popupFeatures, IWindowInfo windowInfo, IBrowserSettings browserSettings, ref bool noJavascriptAccess, out IWebBrowser newBrowser)
        { newBrowser = null!; return true; }
    }

    private sealed class LogoRequestHandler(string packageDirectory, Func<string?> customSymbolPath) : RequestHandler
    {
        private readonly string _root = EnsureTrailingSeparator(packageDirectory);

        internal bool IsAllowedUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
                || url.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsFile) return false;
            try
            {
                var local = Path.GetFullPath(uri.LocalPath);
                if (local.StartsWith(_root, StringComparison.OrdinalIgnoreCase)) return true;
                var custom = customSymbolPath();
                return !string.IsNullOrWhiteSpace(custom) && string.Equals(local, Path.GetFullPath(custom), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static string EnsureTrailingSeparator(string path)
        {
            var full = Path.GetFullPath(path);
            return full.EndsWith(Path.DirectorySeparatorChar) ? full : full + Path.DirectorySeparatorChar;
        }

        protected override bool OnBeforeBrowse(IWebBrowser chromiumWebBrowser, IBrowser browser, IFrame frame, IRequest request, bool userGesture, bool isRedirect)
            => !IsAllowedUrl(request.Url);

        protected override IResourceRequestHandler GetResourceRequestHandler(IWebBrowser chromiumWebBrowser, IBrowser browser, IFrame frame, IRequest request, bool isNavigation, bool isDownload, string requestInitiator, ref bool disableDefaultHandling)
            => new LogoResourceRequestHandler(this);
    }

    private sealed class LogoResourceRequestHandler(LogoRequestHandler parent) : ResourceRequestHandler
    {
        protected override CefReturnValue OnBeforeResourceLoad(IWebBrowser chromiumWebBrowser, IBrowser browser, IFrame frame, IRequest request, IRequestCallback callback)
            => parent.IsAllowedUrl(request.Url) ? CefReturnValue.Continue : CefReturnValue.Cancel;
    }
}
