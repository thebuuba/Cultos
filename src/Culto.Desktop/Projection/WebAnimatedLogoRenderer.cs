using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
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
/// </summary>
public sealed class WebAnimatedLogoRenderer : IAnimatedLogoRenderer
{
    private readonly CultoPackageManifest _manifest;
    private readonly string _entryHtmlPath;
    private readonly Viewbox _host;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private ChromiumWebBrowser? _browser;
    private LogoPlaybackOptions _options = new();
    private bool _disposed;
    private bool _loaded;
    private bool _running;
    private bool _exiting;
    private bool _externalEntranceSync;
    private bool _externalExitSync;
    private double _entranceProgress = 1.0;
    private double _exitProgress;
    private double _liveTimeSeconds;

    public FrameworkElement Visual => _host;
    public bool IsAnimating => _running;
    public bool IsExiting => _exiting;
    public bool IsAutoPaused => false;

    public WebAnimatedLogoRenderer(CultoPackageManifest manifest, string entryHtmlPath)
    {
        _manifest = manifest.Normalize();
        _entryHtmlPath = entryHtmlPath;
        _host = new Viewbox
        {
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnTick;
    }

    public void Configure(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        EnsureBrowser();
        PushConfig();
    }

    public void StartEntrance(LogoPlaybackOptions options, bool externalProgressSync = false)
    {
        _options = (options ?? new()).Normalize();
        EnsureBrowser();
        _exiting = false;
        _externalExitSync = false;
        _externalEntranceSync = externalProgressSync;
        _entranceProgress = 0.0;
        _exitProgress = 0.0;
        _liveTimeSeconds = 0.0;
        _running = true;
        _clock.Restart();
        PushConfig();
        PushFrame();
        _timer.Start();
    }

    public void ShowSettled(LogoPlaybackOptions options)
    {
        _options = (options ?? new()).Normalize();
        EnsureBrowser();
        _exiting = false;
        _externalEntranceSync = false;
        _externalExitSync = false;
        _entranceProgress = 1.0;
        _exitProgress = 0.0;
        _liveTimeSeconds = 0.0;
        _running = true;
        _clock.Restart();
        PushConfig();
        PushFrame();
        _timer.Start();
    }

    public void SyncEntranceProgress(double progress)
    {
        _entranceProgress = Math.Clamp(progress, 0.0, 1.0);
        PushFrame();
    }

    public void CompleteEntranceToLive()
    {
        _externalEntranceSync = false;
        _entranceProgress = 1.0;
        PushFrame();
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
        PushFrame();
        _timer.Start();
    }

    public void SyncExitProgress(double progress)
    {
        _exitProgress = Math.Clamp(progress, 0.0, 1.0);
        PushFrame();
    }

    public void SeekForCapture(LogoPlaybackOptions options, double progress, double liveTimeSeconds)
    {
        _options = (options ?? new()).Normalize();
        EnsureBrowser();
        _timer.Stop();
        _running = false;
        _exiting = false;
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

    private void EnsureBrowser()
    {
        if (_disposed || _browser is not null || !File.Exists(_entryHtmlPath)) return;
        try
        {
            BrowserSourceRuntime.EnsureInitialized();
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
            browser.FrameLoadEnd += (_, args) =>
            {
                if (!args.Frame.IsMain || _disposed) return;
                _loaded = true;
                _host.Dispatcher.BeginInvoke(new Action(() =>
                {
                    PushConfig();
                    PushFrame();
                }));
            };
            _browser = browser;
            _host.Child = browser;
        }
        catch
        {
            // Keep host cleanly empty if Chromium runtime cannot initialize in headless test environments
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_disposed || !_running) return;
        double elapsed = _clock.Elapsed.TotalSeconds;
        if (_exiting)
        {
            if (!_externalExitSync)
                _exitProgress = Math.Clamp(elapsed / Math.Max(0.4, _options.ExitMilliseconds / 1000.0), 0.0, 1.0);
            _liveTimeSeconds += 0.016;
            PushFrame();
            if (!_externalExitSync && _exitProgress >= 1.0)
                Stop();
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
            @params = _options.ExtensionSettings ?? []
        });
        _browser.ExecuteScriptAsync($"if(window.CultoLogo&&typeof window.CultoLogo.configure==='function')window.CultoLogo.configure({payload});");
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
        var b = _browser;
        _browser = null;
        _host.Child = null;
        try { b?.Dispose(); } catch { }
    }
}
