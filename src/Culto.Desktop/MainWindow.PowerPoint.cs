using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private sealed record WarmPowerPointEntry(string Path, int Slide, PowerPointPresentation Presentation, Cue EntryFrame);

    private PowerPointPresentation? _powerPoint, _pendingPowerPoint;
    private WarmPowerPointEntry? _warmPowerPoint;
    private CancellationTokenSource? _powerPointWarmCts, _powerPointLaunchCts;
    private Task? _powerPointWarmStaTask, _powerPointLaunchStaTask;
    private readonly DispatcherTimer _powerPointTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private bool _powerPointTimerReady;
    private Cue? _powerPointCue, _powerPointEntryFrame;
    private bool _powerPointOnAir, _powerPointWaitingForTransition, _powerPointResumePaused;
    private long _powerPointParkToken;
    private readonly List<string> _powerPointFrameFiles = [];
    private readonly Dictionary<string, int> _powerPointLastSlideByPath = new(StringComparer.OrdinalIgnoreCase);

    private void RememberPowerPointSlide(Cue? cue, int slideIndex)
    {
        if (slideIndex < 1) return;
        if (cue?.FilePath is { Length: > 0 } path) _powerPointLastSlideByPath[path] = slideIndex;
        if (SamePowerPoint(cue, _currentPowerPointFile)) _powerPointCursor = slideIndex;
    }

    private int GetRememberedPowerPointSlide(Cue? cue)
    {
        if (cue?.FilePath is { Length: > 0 } path && _powerPointLastSlideByPath.TryGetValue(path, out var saved) && saved >= 1)
            return saved;
        return 1;
    }

    private int ResolveRequestedPowerPointSlide(Cue cue) =>
        SamePowerPoint(cue, _currentPowerPointFile)
            ? Math.Max(1, _powerPointCursor)
            : GetRememberedPowerPointSlide(cue);

    private bool HasReadyPowerPointForCue(Cue cue)
    {
        if (cue.Kind != CueKind.PowerPoint) return true;
        if (_powerPoint?.IsRunning == true && SamePowerPoint(cue, _powerPointCue)) return true;
        if (_warmPowerPoint is { } warm
            && string.Equals(warm.Path, cue.FilePath, StringComparison.OrdinalIgnoreCase)
            && warm.Presentation.IsRunning)
            return true;
        return false;
    }

    private void CancelPendingPowerPointLaunch(bool waitForInFlight = false)
    {
        try { _powerPointLaunchCts?.Cancel(); } catch { }
        _powerPointLaunchCts?.Dispose();
        _powerPointLaunchCts = null;
        if (waitForInFlight && _powerPointLaunchStaTask is { IsCompleted: false } inFlight)
        {
            try { inFlight.Wait(TimeSpan.FromSeconds(4)); } catch { }
        }
    }

    private void CancelWarmPowerPoint()
    {
        try { _powerPointWarmCts?.Cancel(); } catch { }
        _powerPointWarmCts?.Dispose();
        _powerPointWarmCts = null;
    }

    private void DisposeWarmPowerPoint(bool waitForInFlight = false)
    {
        CancelWarmPowerPoint();
        if (waitForInFlight && _powerPointWarmStaTask is { IsCompleted: false } inFlight)
        {
            try { inFlight.Wait(TimeSpan.FromSeconds(4)); } catch { }
        }
        var warm = _warmPowerPoint;
        _warmPowerPoint = null;
        if (warm is not null)
        {
            try { warm.Presentation.Dispose(); } catch { }
        }
    }

    private void SchedulePowerPointPrewarm(Cue? cue)
    {
        if (_closing || !_ready || cue?.Kind != CueKind.PowerPoint || string.IsNullOrWhiteSpace(cue.FilePath) || !File.Exists(cue.FilePath))
            return;
        if (!PowerPointPresentation.IsAvailable) return;
        // Never touch single-instance POWERPNT.EXE while another deck is actively live on air.
        if (_powerPoint?.IsRunning == true && (_powerPointOnAir || SamePowerPoint(cue, _powerPointCue)))
            return;
        var fullPath = Path.GetFullPath(cue.FilePath);
        if (_warmPowerPoint is { } existing
            && string.Equals(existing.Path, fullPath, StringComparison.OrdinalIgnoreCase)
            && existing.Presentation.IsRunning)
            return;

        DisposeWarmPowerPoint(waitForInFlight: false);
        var cts = new CancellationTokenSource();
        _powerPointWarmCts = cts;
        var targetSlide = ResolveRequestedPowerPointSlide(cue);
        var masterVolume = (int)VolumeSlider.Value;
        var cueId = cue.Id;
        var cueTitle = cue.Title;

        // Pure background task that NEVER blocks waiting on WPF Dispatcher (prevents shutdown deadlocks).
        _powerPointWarmStaTask = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(250, cts.Token);
                if (cts.IsCancellationRequested || _closing || PowerPointPresentation.HasActiveLiveShow) return;
                var built = await OpenAndPrestartPowerPointOnStaAsync(fullPath, targetSlide, masterVolume, cueId, cueTitle, isPrewarm: true, cts.Token);
                if (cts.IsCancellationRequested || _closing || PowerPointPresentation.HasActiveLiveShow)
                {
                    await PowerPointStaWorker.RunAsync(() => { try { built.Presentation.Dispose(); } catch { } });
                    return;
                }
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_closing || cts.IsCancellationRequested || !ReferenceEquals(_powerPointWarmCts, cts)
                        || (_powerPoint?.IsRunning == true && SamePowerPoint(cue, _powerPointCue)))
                    {
                        _ = PowerPointStaWorker.RunAsync(() => { try { built.Presentation.Dispose(); } catch { } });
                        return;
                    }
                    if (!string.IsNullOrWhiteSpace(built.TempFramePath))
                        _powerPointFrameFiles.Add(built.TempFramePath);
                    _warmPowerPoint = new WarmPowerPointEntry(fullPath, built.Slide, built.Presentation, built.EntryFrame);
                }));
            }
            catch (OperationCanceledException) { }
            catch { /* Prewarm is best-effort; explicit projection will surface any real Office error. */ }
        });
    }

    private sealed record PrestartedPowerPoint(PowerPointPresentation Presentation, int Slide, Cue EntryFrame, string? TempFramePath);

    private static Task<PrestartedPowerPoint> OpenAndPrestartPowerPointOnStaAsync(
        string fullPath, int requestedSlide, int masterVolume, Guid cueId, string cueTitle, bool isPrewarm, CancellationToken ct) =>
        PowerPointStaWorker.RunAsync(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (isPrewarm && PowerPointPresentation.HasActiveLiveShow)
                throw new OperationCanceledException(ct);
            PowerPointPresentation? prepared = null;
            try
            {
                prepared = new PowerPointPresentation();
                prepared.Open(fullPath);
                ct.ThrowIfCancellationRequested();
                if (isPrewarm && PowerPointPresentation.HasActiveLiveShow)
                    throw new OperationCanceledException(ct);
                prepared.SetAudioMasterVolume(masterVolume);
                prepared.SetAudioGain(0);
                prepared.Start(null, keepOnScreen: false);
                ct.ThrowIfCancellationRequested();
                int targetSlide = Math.Clamp(requestedSlide, 1, prepared.SlideCount);
                if (targetSlide > 1) prepared.GoToSlide(targetSlide);
                prepared.SetPaused(true);

                // Export a crisp 1280x720 entry frame off the UI thread so the incoming transition
                // always has guaranteed rendered slide pixels (offscreen GPU windows may not have
                // painted yet before appearing on air).
                var tempPath = Path.Combine(Path.GetTempPath(), "CultoStudioPowerPoint-" + Guid.NewGuid().ToString("N") + ".png");
                prepared.ExportSlidePreview(targetSlide, tempPath, 1280, 720);
                var entryFrame = new Cue { Id = cueId, Kind = CueKind.Image, Title = cueTitle, FilePath = tempPath };
                return new PrestartedPowerPoint(prepared, targetSlide, entryFrame, tempPath);
            }
            catch
            {
                try { prepared?.Dispose(); } catch { }
                throw;
            }
        }, ct);

    private async Task ProjectPowerPointColdAsync(Cue cue, bool activate, bool preserve)
    {
        CancelPendingPowerPointLaunch();
        DisposeWarmPowerPoint(waitForInFlight: false);
        var cts = new CancellationTokenSource();
        _powerPointLaunchCts = cts;
        var fullPath = Path.GetFullPath(cue.FilePath!);
        var requestedSlide = ResolveRequestedPowerPointSlide(cue);
        var masterVolume = (int)VolumeSlider.Value;
        _powerPointRequestedStart = requestedSlide;
        _preserveAudioForBackdrop = false;
        _preserveAudioForNextCue = preserve;
        _independentScenePreview = false;
        _previewAnimatedLogo = false;
        _preparedScene = null;
        _session.GoLive();
        SetStatus("Preparando PowerPoint…");

        try
        {
            var staTask = OpenAndPrestartPowerPointOnStaAsync(fullPath, requestedSlide, masterVolume, cue.Id, cue.Title, isPrewarm: false, cts.Token);
            _powerPointLaunchStaTask = staTask;
            var built = await staTask;
            if (_closing || cts.IsCancellationRequested || !ReferenceEquals(_powerPointLaunchCts, cts)
                || _session.Live?.Id != cue.Id || _session.Live.Kind != CueKind.PowerPoint)
            {
                _ = PowerPointStaWorker.RunAsync(() => { try { built.Presentation.Dispose(); } catch { } });
                return;
            }
            _powerPointLaunchCts = null;
            cts.Dispose();
            if (!string.IsNullOrWhiteSpace(built.TempFramePath))
                _powerPointFrameFiles.Add(built.TempFramePath);

            _pendingPowerPoint?.Dispose();
            _pendingPowerPoint = built.Presentation;
            _powerPointEntryFrame = built.EntryFrame;

            // If operator triggered Blackout or Logo while PowerPoint was booting, keep it parked
            // offscreen in _pendingPowerPoint so restoring Blackout brings it up immediately.
            if (_session.IsBlackout || _session.IsTextHidden)
            {
                UpdatePowerPointPanel();
                return;
            }

            ShowLiveCue();
            SchedulePlayedSearchReset(cue);
            _isPaused = false;
            UpdateSessionLabels();
            SetStatus($"{(_outputWindow is null ? "Local" : "En pantalla")}: {cue.Title}");
            if (activate) Activate();
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (ReferenceEquals(_powerPointLaunchCts, cts))
            {
                _powerPointLaunchCts = null;
                cts.Dispose();
                SetStatus("No se pudo abrir PowerPoint. " + error.Message, true);
            }
        }
    }

    private bool PreparePowerPointOutput(Cue cue)
    {
        if (cue.Kind != CueKind.PowerPoint) return true;
        PowerPointPresentation? prepared = null;
        try
        {
            if (_powerPoint?.IsRunning == true && SamePowerPoint(cue, _powerPointCue))
            {
                CancelWarmPowerPoint();
                if (_powerPointOnAir) _powerPointResumePaused = _powerPoint.IsPaused;
                RememberPowerPointSlide(_powerPointCue, _powerPoint.SlideIndex);
                _pendingPowerPoint?.Dispose(); _pendingPowerPoint = null;
                _powerPointEntryFrame = _powerPointOnAir
                    ? PowerPointFrameFast(_powerPoint, cue, _powerPoint.SlideIndex, captureFromScreen: _outputDisplay is not null)
                    : PowerPointFrame(_powerPoint, cue, _powerPoint.SlideIndex);
                return true;
            }
            _powerPointRequestedStart = ResolveRequestedPowerPointSlide(cue);

            if (_warmPowerPoint is { } warm
                && string.Equals(warm.Path, Path.GetFullPath(cue.FilePath!), StringComparison.OrdinalIgnoreCase)
                && warm.Presentation.IsRunning)
            {
                CancelWarmPowerPoint();
                _warmPowerPoint = null;
                prepared = warm.Presentation;
                var targetSlide = Math.Clamp(_powerPointRequestedStart, 1, prepared.SlideCount);
                if (targetSlide != warm.Slide)
                {
                    prepared.GoToSlide(targetSlide);
                    prepared.SetPaused(true);
                    _powerPointEntryFrame = PowerPointFrame(prepared, cue, targetSlide);
                }
                else
                {
                    _powerPointEntryFrame = warm.EntryFrame;
                }
                _pendingPowerPoint?.Dispose(); _pendingPowerPoint = prepared;
                return true;
            }

            DisposeWarmPowerPoint(waitForInFlight: false);
            SetStatus("Abriendo PowerPoint…");
            prepared = new PowerPointPresentation();
            prepared.Open(cue.FilePath!);
            prepared.SetAudioMasterVolume((int)VolumeSlider.Value);
            prepared.SetAudioGain(0);
            prepared.Start(null, keepOnScreen: false);
            var clampedSlide = Math.Clamp(_powerPointRequestedStart, 1, prepared.SlideCount);
            if (clampedSlide > 1) prepared.GoToSlide(clampedSlide);
            prepared.SetPaused(true);
            _powerPointEntryFrame = PowerPointFrame(prepared, cue, clampedSlide);
            _pendingPowerPoint?.Dispose(); _pendingPowerPoint = prepared;
            return true;
        }
        catch (Exception error)
        {
            prepared?.Dispose();
            SetStatus("No se pudo abrir PowerPoint. " + error.Message, true);
            return false;
        }
    }

    private void ShowPowerPointOutput()
    {
        if (_pendingPowerPoint is null && _powerPoint?.IsRunning != true) return;
        CancelWarmPowerPoint();
        _powerPointWaitingForTransition = true;
        if (!_powerPointTimerReady)
        {
            _powerPointTimerReady = true;
            _powerPointTimer.Tick += (_, _) =>
            {
                if (_session.IsBlackout || _session.IsTextHidden) return;
                if (_session.Live?.Kind != CueKind.PowerPoint) { _powerPointTimer.Stop(); return; }
                // Wait cleanly without running any blocking COM calls while the visual transition
                // (e.g. Logo animated exit or Blur) plays at a locked 60 FPS.
                if (_output?.IsTransitioning == true) return;

                _powerPointTimer.Stop();
                var starting = _pendingPowerPoint is not null;
                var presentation = _pendingPowerPoint ?? _powerPoint;
                if (presentation is null) return;
                var request = _pendingCuePlayback.Token;
                var fadeInMilliseconds = _pendingCuePlayback.Transitions.AudioFadeInMilliseconds;
                try
                {
                    if (starting)
                    {
                        ReleasePowerPointMonitors();
                        var oldPresentation = _powerPoint;
                        _powerPoint = presentation; _pendingPowerPoint = null;
                        _powerPointResumePaused = false;
                        if (oldPresentation is not null)
                            _ = PowerPointStaWorker.RunAsync(() => { try { oldPresentation.Dispose(); } catch { } });
                    }
                    presentation.SetAudioMasterVolume((int)VolumeSlider.Value);
                    presentation.SetAudioGain(0);
                    var wasPrestarted = starting && presentation.IsRunning;
                    if (starting && !wasPrestarted)
                    {
                        presentation.Start(_outputDisplay, keepOnScreen: true);
                        if (_powerPointRequestedStart > 1) presentation.GoToSlide(Math.Min(_powerPointRequestedStart, presentation.SlideCount));
                    }
                    if (!ReferenceEquals(presentation, _powerPoint) || request != _pendingCuePlayback.Token) return;
                    var intent = _pendingCuePlayback.Complete(request) ?? new CuePlaybackIntent(true, false);
                    _isPaused = _session.IsBlackout || _session.IsTextHidden || intent.IsPaused;
                    if (intent.Restart) presentation.Restart();
                    if (_isPaused || !starting || wasPrestarted) presentation.SetPaused(_isPaused);
                    _powerPointCue = _session.Live!.Copy();
                    _powerPointWaitingForTransition = false;
                    PowerPointPauseButton.Content = _isPaused ? "Continuar" : "Pausar";
                    RoutePowerPointOutput();
                    UpdatePowerPointPosition();
                    if (!_isPaused) FadePowerPointIn(fadeInMilliseconds);
                }
                catch (Exception error) { StopPowerPointOutput(); SetStatus("PowerPoint: " + error.Message, true); }
            };
        }
        _powerPointTimer.Start();
    }

    private Cue PowerPointFrameFast(PowerPointPresentation presentation, Cue cue, int slide, bool captureFromScreen)
    {
        // Fast path (~5-12 ms, zero disk I/O): grab live GPU/DWM pixels straight into a frozen BitmapSource.
        if (presentation.IsRunning && slide == presentation.SlideIndex
            && presentation.CaptureTransitionBitmap(captureFromScreen) is { } bmp)
        {
            var memKey = ProjectionSurface.RegisterMemoryImage(bmp);
            return new Cue { Id = cue.Id, Kind = CueKind.Image, Title = cue.Title, FilePath = memKey };
        }
        // Fallback when not yet on screen: export crisp slide image.
        return PowerPointFrame(presentation, cue, slide);
    }

    private Cue PowerPointFrame(PowerPointPresentation presentation, Cue cue, int slide)
    {
        var path = Path.Combine(Path.GetTempPath(), "CultoStudioPowerPoint-" + Guid.NewGuid().ToString("N") + ".png");
        presentation.ExportTransitionFrame(slide, path);
        _powerPointFrameFiles.Add(path);
        return new Cue { Id = cue.Id, Kind = CueKind.Image, Title = cue.Title, FilePath = path };
    }

    /// <summary>
    /// Seeds _output with the exact live slide pixels while PowerPoint is STILL covering the projector,
    /// waits one single WPF render frame (~16 ms) so MILCore physically draws the frame into _outputWindow's
    /// backbuffer, and ONLY THEN swaps _outputWindow on top and parks PowerPoint offscreen.
    /// This completely eliminates the black flash / double-slide pop when leaving PowerPoint.
    /// </summary>
    private void BeginParkPowerPointOutput(Action afterParked, Action<string>? onError = null)
    {
        var parkToken = ++_powerPointParkToken;
        _powerPointTimer.Stop();
        if (_session.Live?.Kind != CueKind.PowerPoint)
        {
            _pendingPowerPoint?.Dispose(); _pendingPowerPoint = null;
            _powerPointEntryFrame = null; _powerPointWaitingForTransition = false;
        }
        if (_powerPoint?.IsRunning != true)
        {
            afterParked();
            return;
        }

        bool needsRenderFlush = false;
        try
        {
            if (_powerPointOnAir && _powerPointCue is { } cue)
            {
                _powerPointResumePaused = _powerPoint.IsPaused;
                var currentSlide = _powerPoint.SlideIndex;
                RememberPowerPointSlide(cue, currentSlide);
                var frame = PowerPointFrameFast(_powerPoint, cue, currentSlide, captureFromScreen: _outputDisplay is not null);
                _output?.ShowCue(frame);
                _output?.UpdateLayout();
                if (_pendingPowerPoint is null) _powerPointEntryFrame = frame;
                // Only defer parking across composition frames when an external HDMI compositor window
                // actually sits beneath the live PowerPoint HWND; local mode parks synchronously.
                needsRenderFlush = _output is not null && _outputDisplay is not null && _outputWindow is { IsVisible: true };
            }
        }
        catch (Exception error)
        {
            SetStatus("No se pudo capturar el fotograma de PowerPoint: " + error.Message, true);
        }

        void FinishParkAndContinue()
        {
            if (_closing || parkToken != _powerPointParkToken) return;
            try
            {
                if (_outputWindow is not null)
                {
                    _outputWindow.AllowedOverlayHandle = IntPtr.Zero;
                    if (!_outputWindow.IsVisible) _outputWindow.Show();
                    _outputWindow.UpdateLayout();
                    _outputWindow.EnsureTopmost();
                }
                ReleasePowerPointMonitors();
                if (_powerPoint?.IsRunning == true)
                {
                    _powerPoint.Place(null, keepOnScreen: false);
                    _powerPointOnAir = false;
                    _powerPoint.SetAudioGain(0);
                    _powerPoint.SetPaused(true);
                }
                else
                {
                    _powerPointOnAir = false;
                }
                UpdatePresenterContextCache();
            }
            catch (Exception error)
            {
                StopPowerPointOutput(keepPending: true, keepCueRequest: true);
                var msg = "PowerPoint se cerró al ocultar su ventana: " + error.Message;
                if (onError is not null) onError(msg);
                else SetStatus(msg, true);
            }
            afterParked();
        }

        if (!needsRenderFlush)
        {
            FinishParkAndContinue();
            return;
        }

        // Wait one composition frame (capped at 45 ms in case WPF is minimized/headless) so _outputWindow
        // displays the exact frozen slide pixels before PowerPoint steps behind it.
        bool completed = false;
        DispatcherTimer? fallbackTimer = null;
        EventHandler? onRender = null;
        void CompleteOnce()
        {
            if (completed) return;
            completed = true;
            if (onRender is not null) CompositionTarget.Rendering -= onRender;
            fallbackTimer?.Stop();
            FinishParkAndContinue();
        }
        int renderedFrames = 0;
        onRender = (_, _) =>
        {
            if (++renderedFrames < 2) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(CompleteOnce));
        };
        CompositionTarget.Rendering += onRender;
        fallbackTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(45), DispatcherPriority.Send, (_, _) => CompleteOnce(), Dispatcher);
        fallbackTimer.Start();
    }

    private void ParkPowerPointOutput() => BeginParkPowerPointOutput(() => { });

    private void ClearPowerPointFrames()
    {
        ProjectionSurface.ClearMemoryImages();
        foreach (var path in _powerPointFrameFiles)
            try { File.Delete(path); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        _powerPointFrameFiles.Clear();
    }

    private void ReleasePowerPointMonitors()
    {
        LiveMonitor.SetMirrorSource(null); LiveMonitor.SetNativeSource(IntPtr.Zero);
        _powerPointModerator?.Monitor.SetMirrorSource(null); _powerPointModerator?.Monitor.SetNativeSource(IntPtr.Zero);
        PreviewLiveMonitor.SetMirrorSource(null); PreviewLiveMonitor.SetNativeSource(IntPtr.Zero);
    }

    private void RoutePowerPointOutput()
    {
        if (_powerPoint?.IsRunning != true) return;
        var hidden = _session.Live?.Kind != CueKind.PowerPoint || _session.IsBlackout || _session.IsTextHidden || _powerPointWaitingForTransition;
        LiveMonitor.SetMirrorSource(null);
        LiveMonitor.SetNativeSource(IntPtr.Zero);
        _powerPointModerator?.Monitor.SetMirrorSource(null);
        _powerPointModerator?.Monitor.SetNativeSource(IntPtr.Zero);
        _powerPointOnAir = !hidden;
        if (hidden)
        {
            if (_outputWindow is not null)
            {
                _outputWindow.AllowedOverlayHandle = IntPtr.Zero;
                if (!_outputWindow.IsVisible) _outputWindow.Show();
                _outputWindow.EnsureTopmost();
            }
            _powerPoint.Place(null, keepOnScreen: false);
            LiveMonitor.SetNativeSource(IntPtr.Zero);
        }
        else
        {
            // Never hide _outputWindow on HDMI: keep it permanently visible underneath as an opaque
            // TOPMOST shield covering the entire projector so the Windows desktop never flashes.
            _powerPoint.Place(_outputDisplay, keepOnScreen: true);
            if (_outputWindow is not null)
            {
                if (!_outputWindow.IsVisible) _outputWindow.Show();
                _outputWindow.AllowedOverlayHandle = _outputDisplay is not null ? _powerPoint.Handle : IntPtr.Zero;
                _outputWindow.EnsureTopmost();
            }
            // Keep screenClass as an unowned top-level window (on HDMI or anchored at 60 FPS locally)
            // and mirror it directly via DWM thumbnails so native transitions stay smooth.
            LiveMonitor.SetNativeSource(_powerPoint.Handle);
            if (!_isPaused) _powerPoint.EnsureRunning();
        }
        UpdatePresenterContextCache();
        SyncPreviewSource();
        UpdatePowerPointModerator();
    }

    private void StopPowerPointOutput(bool keepPending = false, bool keepCueRequest = false)
    {
        _powerPointParkToken++;
        if (!keepPending) CancelPendingPowerPointLaunch();
        CancelPowerPointAudioFade();
        if (!keepCueRequest) _pendingCuePlayback.Cancel();
        _powerPointTimer.Stop();
        if (!keepPending) { _pendingPowerPoint?.Dispose(); _pendingPowerPoint = null; }
        if (_outputWindow is not null)
        {
            _outputWindow.AllowedOverlayHandle = IntPtr.Zero;
            if (!_outputWindow.IsVisible) _outputWindow.Show();
            _outputWindow.EnsureTopmost();
        }
        LiveMonitor.SetMirrorSource(null);
        LiveMonitor.SetNativeSource(IntPtr.Zero);
        _powerPointModerator?.Monitor.SetMirrorSource(null);
        _powerPointModerator?.Monitor.SetNativeSource(IntPtr.Zero);
        PreviewLiveMonitor.SetMirrorSource(null);
        PreviewLiveMonitor.SetNativeSource(IntPtr.Zero);
        if (_powerPoint?.IsRunning == true)
            try { RememberPowerPointSlide(_powerPointCue, _powerPoint.SlideIndex); } catch { }
        _powerPoint?.Dispose(); _powerPoint = null;
        _powerPointCue = null;
        if (!keepPending) _powerPointEntryFrame = null;
        _powerPointOnAir = _powerPointWaitingForTransition = _powerPointResumePaused = false;
        UpdatePresenterContextCache();
        UpdatePowerPointModerator();
    }

    private void AdvancePresentation(int direction)
    {
        if (_closing) return;
        if (_session.Live?.Kind == CueKind.PowerPoint)
        {
            if (_session.IsBlackout || _session.IsTextHidden) return;
            try
            {
                if (!AdvancePowerPointWithFade(direction))
                    SetStatus("Sin más pasos en esa dirección.");
            }
            catch (System.Runtime.InteropServices.COMException com) when (PowerPointPresentation.IsTransientComError(com.HResult))
            {
                _ = RetryPowerPointAdvanceAsync(_powerPoint, direction);
            }
            catch (Exception error) { StopPowerPointOutput(); SetStatus("PowerPoint: " + error.Message, true); }
            return;
        }
        if (_output is null || _session.Live is null && _clockOverlayOrderCursor is not { BaseCueId: null })
        {
            if (_session.Prepared is null && _plan.Count > 0) PrepareCue(_plan[0]);
            ProjectPreparedWithoutActivation();
        }
        else MoveLive(direction);
    }

    private async Task RetryPowerPointAdvanceAsync(PowerPointPresentation? presentation, int direction)
    {
        if (presentation is null) return;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            await Task.Delay(65);
            if (_closing || !ReferenceEquals(_powerPoint, presentation) || !presentation.IsRunning
                || _session.Live?.Kind != CueKind.PowerPoint || _session.IsBlackout || _session.IsTextHidden)
                return;
            try
            {
                if (!AdvancePowerPointWithFade(direction))
                    SetStatus("Sin más pasos en esa dirección.");
                return;
            }
            catch (System.Runtime.InteropServices.COMException retryCom) when (PowerPointPresentation.IsTransientComError(retryCom.HResult) && presentation.IsRunning)
            {
                if (attempt == 5)
                    SetStatus("PowerPoint ocupado temporalmente; vuelve a intentar.", true);
            }
            catch (Exception error)
            {
                StopPowerPointOutput();
                SetStatus("PowerPoint: " + error.Message, true);
                return;
            }
        }
    }

    private void UpdatePowerPointPosition()
    {
        if (_powerPoint?.IsRunning == true)
        {
            _powerPointSlideIndex = _powerPoint.SlideIndex;
            RememberPowerPointSlide(_powerPointCue, _powerPointSlideIndex);
            NextLiveText.Text = $"Diapositiva {_powerPointSlideIndex} de {_powerPoint.SlideCount}";
        }
        UpdatePowerPointPanel();
    }

    private Cue PowerPointPreview(Cue cue)
    {
        if (SamePowerPoint(cue, _currentPowerPointFile)
            && _powerPointSlidePreviews.ElementAtOrDefault(_powerPointCursor - 1)?.ImagePath is { } previewPath)
            return new Cue { Id = cue.Id, Kind = CueKind.Image, Title = cue.Title, FilePath = previewPath };
        try
        {
            if (cue.FilePath is null) return cue;
            using var zip = ZipFile.OpenRead(cue.FilePath);
            var entry = zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("docProps/thumbnail.", StringComparison.OrdinalIgnoreCase)
                && Path.GetExtension(e.FullName).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg");
            if (entry is null || entry.Length > 10_000_000) return cue;
            var folder = Path.Combine(Path.GetTempPath(), "CultoStudioPreviews");
            Directory.CreateDirectory(folder);
            var destination = Path.Combine(folder, cue.Id.ToString("N") + Path.GetExtension(entry.Name));
            entry.ExtractToFile(destination, overwrite: true);
            return new Cue { Id = cue.Id, Kind = CueKind.Image, Title = cue.Title, FilePath = destination };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { return cue; }
    }
}
