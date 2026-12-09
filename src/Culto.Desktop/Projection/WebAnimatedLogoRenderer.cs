using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CefSharp;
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
    private bool _audioMuted = true;
    private int _audioVolume = 85;
    private double _entranceProgress = 1.0;
    private double _exitProgress;
    private double _liveTimeSeconds;
    public int PaintCount { get; private set; }
    public string? LastError { get; private set; }
    public string? LastConsoleMessage { get; private set; }

    public bool IsReady => _disposed || _browser is null || _ready || (_loadClock.IsRunning && _loadClock.ElapsedMilliseconds >= 4000);

    private double EffectiveNativeGain => _audioMuted || _audioVolume <= 0 ? 0.0 : Math.Pow(_audioVolume / 100d, 3);

    public void SetAudioState(bool muted, int volume)
    {
        bool changed = _audioMuted != muted || _audioVolume != Math.Clamp(volume, 0, 100);
        _audioMuted = muted;
        _audioVolume = Math.Clamp(volume, 0, 100);
        var gain = EffectiveNativeGain;
        if (_nativeAudio is { } audio)
        {
            audio.SetMasterGain(gain);
            if (!audio.HasTail) audio.SetGain(gain);
        }
        if (_loaded && changed) PushConfig();
    }

    internal void BeginAudioFadeOut(TransitionOptions options)
    {
        if (_nativeAudio is not { } audio || audio.HasTail || !audio.HasMemoryAudioRemaining) return;
        var gain = EffectiveNativeGain;
        if (gain <= 0.0001) { DisposeNativeAudio(); return; }
        bool useCathedral = string.Equals(options.AudioFadeEffect, "Cathedral", StringComparison.OrdinalIgnoreCase)
            && options.CathedralIntensityPercent > 0;
        int fadeMs = Math.Clamp(Math.Max(options.AudioFadeOutMilliseconds, 450), 250, 4000);
        int tailMs = useCathedral ? options.CathedralTailMilliseconds : 120;
        int intensity = useCathedral ? options.CathedralIntensityPercent : 0;
        audio.SetMasterGain(gain);
        audio.SetGain(gain);
        audio.BeginAutoFadeOut(fadeMs, tailMs, intensity);
    }

    internal CathedralAudioOutput? DetachAudioTail()
    {
        if (_nativeAudio is not { HasTail: true } tail) return null;
        _nativeAudio = null;
        // Memory-buffered CathedralAudioOutput keeps its PCM array in RAM and fades out cleanly on its own.
        return tail;
    }

    public void BeginEntrancePlayback()
    {
        if (_disposed) return;
        _exiting = false;
        _entranceProgress = 0.0;
        _exitProgress = 0.0;
        _liveTimeSeconds = 0.0;
        _clock.Restart();
        _pendingEntranceStart = !_loaded;
        _pendingSettledPlay = false;
        StartNativeEntranceAudio();
        if (_loaded)
        {
            PushConfig();
            PushStartEntrance();
            if (!_nativeRafSupported) PushFrame();
        }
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
        _timer = new VSyncFrameLoop(OnTick);
    }

    public void Configure(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        PrewarmNativeAudio();
        EnsureBrowser();
        PushConfig();
    }

    public void StartEntrance(LogoPlaybackOptions options, bool externalProgressSync = false)
    {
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
        _pendingEntranceStart = !externalProgressSync && !_loaded;
        _pendingSettledPlay = false;
        _nativeRafActive = false;
        PushConfig();
        if (!externalProgressSync)
        {
            StartNativeEntranceAudio();
            if (_loaded) PushStartEntrance();
        }
        if (!_nativeRafActive) PushFrame();
        _timer.Start();
    }

    public void ShowSettled(LogoPlaybackOptions options)
    {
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
        PushConfig();
        if (_loaded) PushShowSettled();
        if (!_nativeRafActive) PushFrame();
        _timer.Start();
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
        if (options is not null) _options = options.Normalize();
        EnsureBrowser();
        _exiting = true;
        _externalExitSync = externalProgressSync;
        _exitProgress = 0.0;
        _running = true;
        _clock.Restart();
        if (_loaded && _nativeRafSupported)
        {
            PushStartExit();
        }
        else
        {
            _nativeRafActive = false;
            PushFrame();
        }
        _timer.Start();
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
        _timer.Stop();
        _clock.Stop();
        _running = false;
        _exiting = false;
        _nativeRafActive = false;
        _pendingEntranceStart = false;
        _pendingSettledPlay = false;
        if (_nativeAudio is { HasTail: false })
            DisposeNativeAudio();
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
                if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom))
                    return custom;
            }
        }

        // 2) Bundled manifest audio (fullAudio / logoOnlyAudio)
        var rel = isLogoOnly ? _manifest.LogoOnlyAudio : _manifest.FullAudio;
        if (string.IsNullOrWhiteSpace(rel) || string.IsNullOrWhiteSpace(_packageDirectory)) return null;
        var candidate = Path.Combine(_packageDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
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
        var path = ResolveActiveAudioPath();
        if (path is not null) LogoAudioDecoder.PreloadAsync(path, ResolveAudioFadeInMilliseconds());
    }

    private void StartNativeEntranceAudio()
    {
        DisposeNativeAudio();
        if (_disposed || _audioMuted || _audioVolume <= 0) return;
        var path = ResolveActiveAudioPath();
        if (path is null) return;
        var pcm = LogoAudioDecoder.TryDecode(path, ResolveAudioFadeInMilliseconds());
        if (pcm is null || pcm.Length == 0) return;
        try
        {
            var audio = new CathedralAudioOutput();
            var gain = EffectiveNativeGain;
            audio.SetMasterGain(gain);
            audio.SetGain(gain);
            audio.StartMemoryBuffer(pcm);
            _nativeAudio = audio;
        }
        catch (Exception ex)
        {
            LastError = "LogoAudio: " + ex.Message;
            DisposeNativeAudio();
        }
    }

    private void DisposeNativeAudio()
    {
        var audio = _nativeAudio;
        _nativeAudio = null;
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
            Width = 1920,
            Height = 1080,
            Background = Brushes.Transparent,
            Focusable = false,
            BrowserSettings = new BrowserSettings { BackgroundColor = 0, WindowlessFrameRate = 60 },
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
                if (!_nativeRafActive) PushFrame();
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
        if (_exiting)
        {
            if (!_externalExitSync)
                _exitProgress = Math.Clamp(elapsed / Math.Max(0.4, _options.ExitMilliseconds / 1000.0), 0.0, 1.0);
            _liveTimeSeconds += 0.016;
            if (!_nativeRafActive) PushFrame();
            if (!_externalExitSync && _exitProgress >= 1.0)
                Stop();
            return;
        }

        _liveTimeSeconds = elapsed;
        if (!_externalEntranceSync && _entranceProgress < 1.0)
            _entranceProgress = Math.Clamp(elapsed / Math.Max(0.4, _options.EffectiveEntranceMilliseconds / 1000.0), 0.0, 1.0);
        if (!_nativeRafActive) PushFrame();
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
}
