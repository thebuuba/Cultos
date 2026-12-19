using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Culto.Core;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private void ProjectClick(object sender, RoutedEventArgs e) => ProjectPreparedFromInput();
    private void ProjectPrepared() => ProjectPreparedCore(activate: !_handlingStreamDeck);
    private void ProjectPreparedWithoutActivation() => ProjectPreparedCore(activate: false);
    private void ProjectPreparedCore(bool activate, bool preserve = false, bool resolveYouTube = true)
    {
        if (resolveYouTube && TryHandlePreparedScene(activate, preserve, out _)) return;
        CancelPendingPowerPointLaunch();
        _preserveAudioForNextCue = false;
        var cue = _session.Prepared;
        if (cue is null) { SetStatus("Selecciona primero un contenido para preparar."); return; }
        if (resolveYouTube)
        {
            _youTubeLinkProjection?.Cancel();
            if (cue.YouTubeUrl is not null && (cue.Capture is null || _preparedYouTubeLink is not { } prepared
                || prepared.Id != cue.Id || prepared.YouTubeUrl != cue.YouTubeUrl || prepared.Capture != cue.Capture))
            { _ = ProjectYouTubeLinkAsync(cue, activate, preserve); return; }
        }
        if (IsOfrenda30Cue(cue) && !IsOfrenda30LiveOnAir)
        {
            var liveOfrenda = CreateOfrenda30LiveCue(_ofrendaPreparedSlideIndex, preserveId: cue.Id);
            _session.Prepare(liveOfrenda);
            cue = liveOfrenda;
        }
        if (!CheckMedia(cue)) return;
        if (cue.Clock?.Overlay == true && ClockOverlayBlockedByPowerPoint)
        {
            SetStatus("PowerPoint nativo no admite el reloj superpuesto. Elige Pantalla completa para proyectar el reloj.", true);
            return;
        }
        if (!EnsureOutput()) return;
        if (cue.Clock is { Overlay: true })
        {
            ProjectClockOverlay(cue);
            if (activate) Activate();
            return;
        }
        _clockOverlayOrderCursor = null;
        if (cue.Clock is not null) { _output!.SetClockOverlay(null); _activeClockOverlayCue = null; }
        if (cue.Kind == CueKind.PowerPoint && !HasReadyPowerPointForCue(cue))
        {
            _ = ProjectPowerPointColdAsync(cue, activate, preserve);
            return;
        }
        if (!PreparePowerPointOutput(cue)) return;
        _preserveAudioForBackdrop = false;
        _preserveAudioForNextCue = preserve;
        _liveReading = _preparedReading;
        _preparedBibleStyleChanged = false;
        UsePreparedMediaView();
        _pendingLiveStartTimeSeconds = CapturePreparedStartTimeSeconds(cue);
        _independentScenePreview = false;
        _previewAnimatedLogo = false;
        _preparedScene = null;
        if (cue.Kind == CueKind.WindowCapture && cue.Capture is not null)
        {
            _preview.StageWindowCaptureForHandoff(cue.Capture);
            UpdateBrowserCaptureCompatibility();
            EnsureCapturedBrowsersBehindConsole();
        }
        _session.GoLive();
        ShowLiveCue();
        SchedulePlayedSearchReset(cue);
        _isPaused = false;
        UpdateSessionLabels();
        SetStatus($"{(_outputWindow is null ? "Local" : "En pantalla")}: {cue.Title}");
        if (activate) Activate();
    }
    private bool CheckMedia(Cue cue)
    {
        if (cue.Kind == CueKind.Note) { SetStatus("Esta nota es privada y no se proyecta."); return false; }
        if (cue.Clock is { } clock)
        {
            try
            {
                if (cue.Kind != CueKind.Text) throw new ArgumentException("El reloj debe ser una fuente de texto.");
                clock.Validate(); return true;
            }
            catch (ArgumentException error) { SetStatus("Reloj: " + error.Message, true); return false; }
        }
        if (cue.YouTubeUrl is { } address)
        {
            if (cue.Kind != CueKind.WindowCapture || !YouTubeLink.TryParse(address, out _))
            { SetStatus("El enlace de YouTube no es válido.", true); return false; }
            if (cue.Capture is null) return true;
        }
        if (cue.Kind == CueKind.Scene)
        {
            try { (cue.Scene ?? throw new ArgumentException("Configura las capas de la escena.")).Validate(); }
            catch (ArgumentException error) { SetStatus(error.Message, true); return false; }
            return cue.Scene.Layers.Where(layer => layer.Visible).All(layer => CheckMedia(layer.Source));
        }
        if (cue.ProgramTitle is { } program && !ProgramTitleAvailable(program))
        { SetStatus("Completa el tema y el propósito con una imagen disponible o texto. Edita la escena.", true); return false; }
        if (cue.ImagePages is { Count: > 0 } imagePages)
        {
            var missing = imagePages.FirstOrDefault(path => string.IsNullOrWhiteSpace(path) || !File.Exists(path));
            if (missing is not null)
            {
                SetStatus("Falta una imagen en «" + cue.Title + "»: " + Path.GetFileName(missing) + ". Edita la escena.", true);
                return false;
            }
        }
        if (cue.Kind == CueKind.BrowserSource)
        {
            try
            {
                (cue.Browser ?? throw new ArgumentException("Configura el archivo HTML o la URL.")).Validate();
                return true;
            }
            catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
            { SetStatus("Navegador: " + error.Message + " La salida actual se conserva.", true); return false; }
        }
        if (cue.Kind == CueKind.WindowCapture)
        {
            try
            {
                _ = WindowCaptureCatalog.Resolve(cue.Capture ?? throw new InvalidOperationException("Selecciona una ventana."));
                if (!ObsWindowCaptureClient.IsAvailable) throw new InvalidOperationException("Falta el motor de captura incluido.");
                return true;
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException)
            { SetStatus("Captura: " + error.Message, true); return false; }
        }
        if (cue.Kind is not (CueKind.Image or CueKind.Video or CueKind.Audio or CueKind.PowerPoint)) return true;
        if (cue.Kind == CueKind.Image && ProjectionSurface.IsMemoryImage(cue.FilePath)) return true;
        try
        {
            if (string.IsNullOrWhiteSpace(cue.FilePath) || !File.Exists(cue.FilePath))
                throw new FileNotFoundException("No se encuentra el archivo.");
            using var stream = File.Open(cue.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (cue.Kind == CueKind.Image)
                _ = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or FileFormatException)
        {
            SetStatus("No se puede abrir «" + cue.Title + "». La proyección actual se conserva. " + error.Message, true);
            return false;
        }
    }
    private bool EnsureOutput()
    {
        if (_output is not null) return true;
        try
        {
            _output = _standbyOutput ?? new ProjectionSurface(smoothTransitions: true);
            _standbyOutput = null;
            _output.Volume = (int)VolumeSlider.Value;
            _output.Loop = LoopCheck.IsChecked == true;
            _output.BackgroundImagePath = _workspace.BackgroundImagePath;
            _output.LogoOptions = ActiveLiveLogoOptions;
            _output.BibleStyle = _workspace.BibleStyle.Normalize();
            _output.Transitions = _workspace.Transitions.Normalize();
            _output.PlaybackError += OnOutputPlaybackError;
            var initialCue = WithYouTubeLayout(_session.Live);
            _output.ShowCue(initialCue, blackout: true);
            _output.ShowCue(initialCue, _session.IsBlackout, _session.IsTextHidden);
            AttachLocalOutput();
            return true;
        }
        catch (Exception ex) { SetStatus("No se pudo abrir la proyección: " + ex.Message, true); return false; }
    }
    private void OnOutputPlaybackError(string message)
    {
        var output = _output;
        var requested = _session.Live;
        if (output is null) return;
        var displayed = output.DisplayedCue;
        var blackout = output.DisplayedBlackout;
        var hidden = output.DisplayedHidden;
        Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(output, _output) || !ReferenceEquals(requested, _session.Live)) return;
            if (output.IsTransitioning) { SetStatus(message, true); return; }
            _session.RestoreOutput(displayed, blackout, hidden);
            if (displayed is null || IndexOfReadingCue(_liveReading, displayed.Id) < 0) _liveReading = null;
            _isPaused = output.IsPaused;
            UpdateSessionLabels();
            SetStatus(message, true);
        });
    }
    private void DetachLocalOutput()
    {
        if (_output is not null && ReferenceEquals(_output.Parent, LocalOutputDepot))
            LocalOutputDepot.Children.Remove(_output);
    }
    private void AttachLocalOutput()
    {
        if (_output is null) return;
        // Host _output inside a zero-size clipped Canvas in MainWindow so Chromium-backed
        // surfaces (HTML animated logos and browser sources) have a real HwndSource and
        // Loaded lifecycle even without an external HDMI window.
        var size = MonitorOutputSize();
        _output.Width = size.Width; _output.Height = size.Height;
        if (_output.Parent is null)
            LocalOutputDepot.Children.Add(_output);
        _output.Measure(size);
        _output.Arrange(new Rect(size));
        _output.UpdateLayout();
        LiveMonitor.SetLocalSource(_output);
        UpdateMonitorGeometry();
        SyncPreviewSource();
    }
    private void OpenOutput(DisplayInfo display, bool test)
    {
        CloseExternalOutput();
        if (!EnsureOutput()) return;
        DetachLocalOutput();
        _output!.Width = _output.Height = double.NaN;
        _outputWindow = new ProjectionWindow(_output, pauseOnClose: false);
        _outputDisplay = display; _outputIsTest = test;
        var window = _outputWindow;
        window.Closed += (_, _) =>
        {
            if (!ReferenceEquals(window, _outputWindow)) return;
            window.Content = null;
            _outputWindow = null; _outputDisplay = null; _outputIsTest = false;
            LiveMonitor.SetSource(null);
            AttachLocalOutput(); RoutePowerPointOutput(); UpdateSessionLabels();
            SetStatus("HDMI desactivado · reproducción local.");
        };
        DisplayService.PlaceWindow(window, display, fullscreen: !test);
        window.Show();
        window.SizeChanged += (_, _) => UpdateMonitorGeometry();
        LiveMonitor.SetSource(window);
        UpdateMonitorGeometry();
        RoutePowerPointOutput();
        _workspace.DisplayDevice = display.DeviceName;
        SaveWorkspace();
        OutputStatusText.Text = test ? "Ventana de ensayo en este monitor" : $"Salida HDMI · {display.Width} × {display.Height}";
        UpdateSessionLabels();
        Activate();
    }
    private void CloseExternalOutput()
    {
        var window = _outputWindow;
        _outputWindow = null; _outputDisplay = null; _outputIsTest = false;
        LiveMonitor.SetSource(null);
        if (window is not null) { window.Content = null; window.Close(); }
        AttachLocalOutput();
        RoutePowerPointOutput();
        if (_ready) UpdateSessionLabels();
    }
    private void CloseOutput()
    {
        _clockOverlayOrderCursor = null; _activeClockOverlayCue = null;
        _youTubeLinkProjection?.Cancel();
        _videoListPlayback.Cancel();
        _activeVideoListItem = null;
        StopLogo();
        ClearLiveLogoState();
        CancelPendingPowerPointLaunch(waitForInFlight: true);
        DisposeWarmPowerPoint(waitForInFlight: true);
        StopPowerPointOutput();
        ProjectionSurface.ClearStagedWindowCaptureHandoff();
        ObsWindowCaptureClient.DisposeStandby();
        CloseExternalOutput();
        LiveMonitor.SetLocalSource(null);
        PreviewLiveMonitor.SetLocalSource(null);
        _outputPlayerWindow?.Monitor.SetLocalSource(null);
        DetachLocalOutput();
        _output?.SetPaused(true); _output?.Dispose(); _output = null;
        ClearPowerPointFrames();
        _standbyOutput?.Dispose(); _standbyOutput = null;
        _isPaused = true;
        if (_ready) UpdateSessionLabels();
    }
    private void DisplayClick(object sender, RoutedEventArgs e)
    {
        var operatorDevice = DisplayService.GetWindowDevice(this);
        var dialog = new DisplayDialog(DisplayService.GetDisplays().Where(d => d.DeviceName != operatorDevice).ToArray(), _workspace.DisplayDevice) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (dialog.CloseOutput) { CloseExternalOutput(); SetStatus("HDMI desactivado · reproducción local."); return; }
        if (dialog.SelectedDisplay is null) return;
        var display = DisplayService.GetDisplays().FirstOrDefault(d => d.DeviceName == dialog.SelectedDisplay.DeviceName
            && d.DeviceName != DisplayService.GetWindowDevice(this));
        if (display is null) { SetStatus("La pantalla seleccionada ya no está disponible.", true); return; }
        OpenOutput(display, test: false);
        SetStatus("Salida abierta.");
    }
    private void ToggleOutputClick(object sender, RoutedEventArgs e)
    {
        if (_outputWindow is not null) { CloseExternalOutput(); SetStatus("HDMI desactivado · reproducción local."); return; }
        var display = DisplayService.SelectOutput(DisplayService.GetDisplays(), _workspace.DisplayDevice, DisplayService.GetWindowDevice(this));
        if (display is null) { UpdateOutputSwitchLabel(); SetStatus("Sin pantalla externa. La reproducción local sigue disponible."); return; }
        OpenOutput(display, test: false);
        UpdateOutputSwitchLabel();
        SetStatus("HDMI activado.");
    }
    private void MoveLive(int delta)
    {
        var clockCursor = _clockOverlayOrderCursor is { } savedCursor && savedCursor.BaseCueId == _session.Live?.Id
            ? _clockOverlayOrderCursor : null;
        if (_output is null || _session.Live is null && clockCursor is null) { SetStatus("Proyecta primero un elemento del culto."); return; }
        _workspace.Plan.Items = _plan.ToList();
        var index = _plan.ToList().FindIndex(c => c.Id == (clockCursor?.CueId ?? _session.Live?.Id));
        var steppedMultiPage = false;
        if (clockCursor is null && _session.Live?.HasMultiplePages == true)
        {
            if (!CheckMedia(_session.Live)) return;
            if (!_session.MoveProgramTitle(delta))
            {
                SetStatus(_session.Live.ProgramTitle is not null
                    ? "El título del programa tiene dos pantallas: Tema y Propósito."
                    : "Has llegado al límite de imágenes de esta escena.");
                return;
            }
            _preparedReading = null; _liveReading = null;
            steppedMultiPage = true;
        }
        else if (index >= 0)
        {
            var nextIndex = index + delta;
            while (nextIndex >= 0 && nextIndex < _plan.Count && _plan[nextIndex].Kind == CueKind.Note)
                nextIndex += Math.Sign(delta);
            if (nextIndex < 0 || nextIndex >= _plan.Count) { SetStatus("Has llegado al límite del orden de culto."); return; }
            if (_plan[nextIndex].YouTubeUrl is not null || _plan[nextIndex].Clock is not null || _plan[nextIndex].Kind == CueKind.PowerPoint || clockCursor is not null)
            {
                _preparedReading = null; _liveReading = null;
                PrepareCue(_plan[nextIndex]); ProjectPreparedWithoutActivation(); return;
            }
            _youTubeLinkProjection?.Cancel();
            if (!CheckMedia(_plan[nextIndex])) return;
            if (!PreparePowerPointOutput(_plan[nextIndex])) return;
            if (!_session.Move(_workspace.Plan, delta)) return;
            _preparedReading = null;
            _liveReading = null;
        }
        else if (_liveReading is not null && _session.Live is not null)
        {
            var currentReadingIndex = IndexOfReadingCue(_liveReading, _session.Live.Id);
            if (currentReadingIndex < 0) { SetStatus("El contenido en vivo no pertenece a esta lectura. Prepara un pasaje y pulsa Proyectar."); return; }
            var readingIndex = currentReadingIndex + delta;
            if (readingIndex < 0 || readingIndex >= _liveReading.Count) { SetStatus("Has llegado al final de la lectura preparada."); return; }
            _preparedReading = _liveReading;
            _session.Prepare(_liveReading[readingIndex]); _session.GoLive();
            SyncBibleSelectionToLiveCue(_session.Live);
        }
        else { SetStatus("Este contenido no pertenece al orden. Prepara el siguiente y pulsa Proyectar."); return; }
        _preparedBibleStyleChanged = false;
        if (steppedMultiPage && _workspace.SceneTiles.FirstOrDefault(s => s.Cue?.Id == _session.Live?.Id) is { } multiPageScene)
            WithSceneTransition(multiPageScene, ShowLiveCue);
        else ShowLiveCue();
        _isPaused = false;
        RenderPreparedPreview();
        UpdateSessionLabels();
        SetStatus("En pantalla: " + _session.Live!.Title);
    }
    private void ProgramTitlePreviousClick(object sender, RoutedEventArgs e) => AdvancePresentation(-1);
    private void ProgramTitleNextClick(object sender, RoutedEventArgs e) => AdvancePresentation(1);
    private void ToggleBlackout()
    {
        if (_output is null) { SetStatus("La salida ya está cerrada."); return; }
        _preserveAudioForBackdrop = false;
        _session.ToggleBlackout();
        if (_session.IsTextHidden && !_session.IsBlackout) { ShowLogo(); return; }
        ApplyBackdropTransition();
        _isPaused = true;
        UpdateSessionLabels();
        SetStatus(_session.IsBlackout ? "Salida en negro; reproducción pausada." : "Imagen restaurada; reproducción pausada.");
    }
    private void PauseClick(object sender, RoutedEventArgs e) => TogglePause();
    private void TogglePause()
    {
        if (HasBackgroundFileAudio) { _isPaused = !_output!.IsPaused; _output.SetPausedWithFade(_isPaused); UpdatePlayButton(PauseButton, _isPaused, false); return; }
        if (_session.Live?.Kind == CueKind.WindowCapture) return;
        if (TogglePendingCuePause()) return;
        if (_session.Live?.Kind == CueKind.PowerPoint && _powerPoint is not null)
        {
            if (_session.IsBlackout || _session.IsTextHidden) return;
            _isPaused = !_isPaused;
            if (_isPaused) FadePowerPointOut(() => _powerPoint?.SetPaused(true));
            else { _powerPoint.SetPaused(false); FadePowerPointIn(); }
            PowerPointPauseButton.Content = _isPaused ? "Continuar" : "Pausar";
            return;
        }
        if (_output is null || _session.Live?.Kind is not (CueKind.Video or CueKind.Audio)) return;
        if (_session.IsBlackout || _session.IsTextHidden) { SetStatus("Restaura la imagen antes de continuar el video."); return; }
        _isPaused = !_output.IsPaused;
        _output.SetPausedWithFade(_isPaused);
        UpdatePlayButton(PauseButton, _isPaused, false);
        if (_session.Live?.Kind == CueKind.WindowCapture) UpdateCapturePlayButton();
    }
    private void RestartClick(object sender, RoutedEventArgs e) => RestartMedia();
    private void RestartMedia()
    {
        if (HasBackgroundFileAudio) { _output!.Restart(); _isPaused = false; return; }
        if (RestartPendingCue()) return;
        if (_session.Live?.Kind == CueKind.PowerPoint && _powerPoint is not null)
        {
            if (_session.IsBlackout || _session.IsTextHidden) return;
            var transitions = _workspace.Transitions.Normalize();
            FadePowerPointOut(() => { _powerPoint?.Restart(); UpdatePowerPointPosition(); FadePowerPointIn(transitions.AudioFadeInMilliseconds); },
                transitions.AudioFadeOutMilliseconds);
            _isPaused = false;
            PowerPointPauseButton.Content = "Pausar"; return;
        }
        if (_output is null || _session.Live?.Kind is not (CueKind.Video or CueKind.Audio)) return;
        if (_session.IsBlackout || _session.IsTextHidden) { SetStatus("Restaura la imagen antes de reiniciar el video."); return; }
        _output.Restart(); _isPaused = false;
    }
    private System.Windows.Threading.DispatcherTimer? _volumeSaveTimer;
    private void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VolumeText is not null) VolumeText.Text = $"{(int)e.NewValue} %";
        if (e.NewValue > 0) _audibleVolume = e.NewValue;
        UpdateMuteButton();
        if (_output is not null) _output.Volume = (int)e.NewValue;
        try { _powerPoint?.SetAudioMasterVolume((int)e.NewValue); }
        catch (Exception error) { SetStatus("PowerPoint: " + error.Message, true); }
        if (_ready)
        {
            _volumeSaveTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(350), System.Windows.Threading.DispatcherPriority.Background, (_, _) =>
            {
                _volumeSaveTimer?.Stop();
                if (!_closing) SaveWorkspace();
            }, Dispatcher);
            _volumeSaveTimer.Stop();
            _volumeSaveTimer.Start();
        }
    }
    private void LoopChanged(object sender, RoutedEventArgs e)
    { if (_output is not null) _output.Loop = LoopCheck.IsChecked == true; if (_ready) SaveWorkspace(); }
    private void PositionSeek(object sender, MouseButtonEventArgs e)
    { SeekOutput(); _outputScrubbing = false; }
    private static string FormatTime(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) seconds = 0;
        var span = TimeSpan.FromSeconds(seconds);
        return span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"m\:ss");
    }
    private void TimerTick(object? sender, EventArgs e)
    {
        if (_holdingBiblePreview) SyncPreviewSource();
        UpdateBrowserCaptureCompatibility();
        if (_output?.IsPreparingPlaybackEngine == true) SetStatus("Preparando reproductor…");
        else if (StatusText.Text == "Preparando reproductor…")
            SetStatus(_output?.DisplayedCue is { } ready ? "En pantalla: " + ready.Title : "Reproductor preparado.");
        _powerPoint?.SuppressOwnedPauseToolbar();
        if (_powerPoint is not null && !_powerPoint.IsRunning && !(_pendingCuePlayback.IsPending && _pendingCuePlayback.IsPresented))
        {
            if (_pendingCuePlayback.IsPending)
            {
                var token = _pendingCuePlayback.Token;
                StopPowerPointOutput(keepPending: true, keepCueRequest: true);
                CommitPendingCue(token);
            }
            else
            {
                StopPowerPointOutput();
                SetStatus("La presentación de PowerPoint se cerró. Puedes enviarla otra vez desde el orden.", true);
            }
        }
        if (_output is not null)
        {
            var duration = _output.Duration; var position = _output.Position;
            if (!_outputScrubbing) TimeText.Text = FormatTime(position);
            OutputDurationText.Text = FormatTime(duration);
            PositionSlider.IsEnabled = duration > 0 && CanControlFileMedia;
            if (!_outputScrubbing && !PositionSlider.IsMouseCaptureWithin) PositionSlider.Value = duration > 0 ? Math.Clamp(position / duration, 0, 1) : 0;
            if (HasBackgroundFileAudio || _session.Live?.Kind is CueKind.Video or CueKind.Audio or CueKind.WindowCapture)
            {
                _isPaused = _pendingCuePlayback.IsPending
                    ? _session.IsBlackout || _session.IsTextHidden || _pendingCuePlayback.Intent.IsPaused : _output.IsPaused;
                UpdatePlayButton(PauseButton, _isPaused, false);
                if (_session.Live?.Kind == CueKind.WindowCapture) UpdateCapturePlayButton();
            }
        }
        AdvanceVideoListIfEnded();
        UpdateOutputPlayer();
        UpdatePreviewPlaybackUi();
        UpdatePreviewViewer();
        UpdateBackgroundAudioState();
        PollPowerPointPosition();
        UpdatePowerPointPanel();
        if (++_displayTick < 10) return;
        _displayTick = 0;
        CheckOutputDisplayChange();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_closing) return;
        Dispatcher.BeginInvoke(new Action(CheckOutputDisplayChange));
    }

    private void CheckOutputDisplayChange()
    {
        if (_closing) return;
        if (_outputDisplay is { } expected)
        {
            var current = DisplayService.GetDisplays().FirstOrDefault(d => d.DeviceName == expected.DeviceName);
            if (current is null)
            {
                CloseExternalOutput();
                SetStatus("HDMI desconectado · reproducción local.", true);
            }
            else if (!_outputIsTest && _outputWindow is not null
                && (current.Width != expected.Width || current.Height != expected.Height
                    || current.Left != expected.Left || current.Top != expected.Top))
            {
                _outputDisplay = current;
                DisplayService.PlaceWindow(_outputWindow, current, fullscreen: true);
                RoutePowerPointOutput();
                OutputStatusText.Text = $"Salida HDMI · {current.Width} × {current.Height}";
                UpdateMonitorGeometry();
            }
        }
        UpdateOutputSwitchLabel();
    }
}
