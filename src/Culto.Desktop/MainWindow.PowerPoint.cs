using System.IO.Compression;
using System.Windows;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private PowerPointPresentation? _powerPoint, _pendingPowerPoint;
    private readonly DispatcherTimer _powerPointTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private bool _powerPointTimerReady;
    private Cue? _powerPointCue, _powerPointEntryFrame;
    private bool _powerPointOnAir, _powerPointWaitingForTransition, _powerPointResumePaused;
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

    private bool PreparePowerPointOutput(Cue cue)
    {
        if (cue.Kind != CueKind.PowerPoint) return true;
        PowerPointPresentation? prepared = null;
        try
        {
            if (_powerPoint?.IsRunning == true && SamePowerPoint(cue, _powerPointCue))
            {
                if (_powerPointOnAir) _powerPointResumePaused = _powerPoint.IsPaused;
                RememberPowerPointSlide(_powerPointCue, _powerPoint.SlideIndex);
                _pendingPowerPoint?.Dispose(); _pendingPowerPoint = null;
                _powerPointEntryFrame = PowerPointFrame(_powerPoint, cue, _powerPoint.SlideIndex);
                return true;
            }
            _powerPointRequestedStart = SamePowerPoint(cue, _currentPowerPointFile)
                ? Math.Max(1, _powerPointCursor)
                : GetRememberedPowerPointSlide(cue);
            SetStatus("Abriendo PowerPoint…");
            prepared = new PowerPointPresentation();
            prepared.Open(cue.FilePath!);
            _powerPointEntryFrame = PowerPointFrame(prepared, cue, Math.Clamp(_powerPointRequestedStart, 1, prepared.SlideCount));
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
        _powerPointWaitingForTransition = true;
        if (!_powerPointTimerReady)
        {
            _powerPointTimerReady = true;
            _powerPointTimer.Tick += (_, _) =>
            {
                if (_session.IsBlackout || _session.IsTextHidden) return;
                if (_session.Live?.Kind != CueKind.PowerPoint) { _powerPointTimer.Stop(); return; }
                // Pre-start the pending slideshow offscreen while the visual transition is still running
                // so that the handoff on the final frame is instantaneous (< 5 ms).
                if (_output?.IsTransitioning == true)
                {
                    if (_pendingPowerPoint is { } prestart && !prestart.IsRunning)
                    {
                        try
                        {
                            prestart.SetAudioMasterVolume((int)VolumeSlider.Value);
                            prestart.SetAudioGain(0);
                            prestart.Start(null, keepOnScreen: false);
                            if (_powerPointRequestedStart > 1) prestart.GoToSlide(Math.Min(_powerPointRequestedStart, prestart.SlideCount));
                            prestart.SetPaused(true);
                        }
                        catch (Exception error) { StopPowerPointOutput(); SetStatus("PowerPoint: " + error.Message, true); }
                    }
                    return;
                }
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
                        _powerPoint?.Dispose();
                        _powerPoint = presentation; _pendingPowerPoint = null;
                        _powerPointResumePaused = false;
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

    private Cue PowerPointFrame(PowerPointPresentation presentation, Cue cue, int slide)
    {
        var path = Path.Combine(Path.GetTempPath(), "CultoStudioPowerPoint-" + Guid.NewGuid().ToString("N") + ".png");
        presentation.ExportTransitionFrame(slide, path);
        _powerPointFrameFiles.Add(path);
        return new Cue { Id = cue.Id, Kind = CueKind.Image, Title = cue.Title, FilePath = path };
    }

    private void ParkPowerPointOutput()
    {
        _powerPointTimer.Stop();
        if (_session.Live?.Kind != CueKind.PowerPoint)
        { _pendingPowerPoint?.Dispose(); _pendingPowerPoint = null; _powerPointEntryFrame = null; _powerPointWaitingForTransition = false; }
        if (_powerPoint?.IsRunning != true) return;
        try
        {
            if (_powerPointOnAir && _powerPointCue is { } cue)
            {
                // Seed the compositor before detaching the native HWND so the outgoing transition
                // starts from the exact current slide pixels without revealing the Windows desktop.
                _powerPointResumePaused = _powerPoint.IsPaused;
                var currentSlide = _powerPoint.SlideIndex;
                RememberPowerPointSlide(cue, currentSlide);
                var frame = PowerPointFrame(_powerPoint, cue, currentSlide);
                _output?.ShowCue(frame);
                _output?.UpdateLayout();
                if (_pendingPowerPoint is null) _powerPointEntryFrame = frame;
            }
        }
        catch (Exception error) { SetStatus("No se pudo capturar el fotograma de PowerPoint: " + error.Message, true); }
        try
        {
            // Raise the HDMI shield window ABOVE PowerPoint BEFORE moving PowerPoint offscreen
            // so the Windows desktop wallpaper can never flash between frames.
            if (_outputWindow is not null)
            {
                _outputWindow.AllowedOverlayHandle = IntPtr.Zero;
                if (!_outputWindow.IsVisible) _outputWindow.Show();
                _outputWindow.UpdateLayout();
                _outputWindow.EnsureTopmost();
            }
            ReleasePowerPointMonitors();
            _powerPoint.Place(null, keepOnScreen: false); _powerPointOnAir = false;
            _powerPoint.SetPaused(true); _powerPoint.SetAudioGain(0);
        }
        catch (Exception error)
        {
            StopPowerPointOutput(keepPending: true, keepCueRequest: true);
            SetStatus("PowerPoint se cerró al ocultar su ventana: " + error.Message, true);
        }
    }

    private void ClearPowerPointFrames()
    {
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
        SyncPreviewSource();
        UpdatePowerPointModerator();
    }

    private void StopPowerPointOutput(bool keepPending = false, bool keepCueRequest = false)
    {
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
                System.Threading.Thread.Sleep(40);
                try
                {
                    if (!AdvancePowerPointWithFade(direction))
                        SetStatus("Sin más pasos en esa dirección.");
                }
                catch (System.Runtime.InteropServices.COMException retryCom) when (PowerPointPresentation.IsTransientComError(retryCom.HResult) && _powerPoint?.IsRunning == true)
                {
                    SetStatus("PowerPoint ocupado temporalmente; vuelve a intentar.", true);
                }
                catch (Exception error)
                {
                    StopPowerPointOutput();
                    SetStatus("PowerPoint: " + error.Message, true);
                }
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
