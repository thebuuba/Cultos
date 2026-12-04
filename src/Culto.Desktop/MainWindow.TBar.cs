using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Projection;

namespace Culto.Desktop;

public partial class MainWindow
{
    private bool _tBarActive;
    private bool _tBarUpdating;
    private Cue? _tBarPreparedCue;

    private void AttachOutputTBarEvents(ProjectionSurface output)
    {
        output.ManualTransitionProgressChanged += progress =>
        {
            if (!_ready) return;
            Dispatcher.BeginInvoke(() => UpdateTBarUi(progress * 100.0, active: true));
        };
        output.ManualTransitionCompleted += committed =>
        {
            if (!_ready) return;
            Dispatcher.BeginInvoke(() => OnManualTBarCompleted(committed));
        };
    }

    private bool TryFinishManualTBarOnProject(bool activate)
    {
        if (!_tBarActive || _output is null || !_output.IsManualTransitionActive) return false;
        _output.CommitManualTransition(immediate: false);
        if (activate) Activate();
        return true;
    }

    private void CancelTBarIfActive()
    {
        if (!_tBarActive) return;
        _output?.CancelManualTransition();
        ResetTBarUi();
    }

    private void ManualTBarValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _tBarUpdating) return;
        var value = Math.Clamp(e.NewValue, 0, 100);

        if (!_tBarActive)
        {
            if (value <= 1.0) { UpdateTBarUi(0, active: false); return; }
            if (!StartManualTBar())
            {
                ResetTBarUi();
                return;
            }
        }

        UpdateTBarUi(value, active: true);
        _output?.SetManualTransitionProgress(value / 100.0);

        if (value >= 98.0)
            _output?.CommitManualTransition(immediate: true);
    }

    private void ManualTBarMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_ready || !_tBarActive || _output is null) return;
        var value = ManualTBarSlider.Value;
        if (value <= 3.0)
            _output.CancelManualTransition();
        else if (value >= 95.0)
            _output.CommitManualTransition(immediate: true);
    }

    private bool StartManualTBar()
    {
        var cue = _session.Prepared;
        if (cue is null)
        {
            SetStatus("Prepara primero un contenido para usar la palanca T-Bar.");
            return false;
        }
        if (cue.Kind == CueKind.PowerPoint || cue.Clock?.Overlay == true || cue.YouTubeUrl is not null && cue.Capture is null
            || IsPreviewingConfiguredAnimatedLogo
            || _preparedScene is { } prepared && prepared.CueId == cue.Id
                && (_workspace.SceneTiles.FirstOrDefault(s => s.Id == prepared.Id)?.Action is "logo" or "blackout"
                    || string.Equals(prepared.Id, "logo", StringComparison.Ordinal)))
        {
            SetStatus("Este contenido se proyecta directamente con el botón Proyectar.");
            return false;
        }
        if (!CheckMedia(cue) || !EnsureOutput()) return false;

        var resolved = ResolvePreparedTransitionForCue(cue);
        _output!.Transitions = resolved.Options;
        _output.UseSeparateBibleEntryTransition = resolved.IsBibleEntry;
        var startSec = CapturePreparedStartTimeSeconds(cue, clearAfterCapture: false);
        if (!_output.BeginManualTransition(ApplyPendingStartTime(WithYouTubeLayout(cue), startSec)!)) return false;
        _tBarActive = true;
        _tBarPreparedCue = cue;
        SetStatus($"T-Bar manual: mezclando «{cue.Title}»…");
        return true;
    }

    private void OnManualTBarCompleted(bool committed)
    {
        var cue = _tBarPreparedCue;
        ResetTBarUi();
        if (committed && cue is not null)
        {
            _preserveAudioForBackdrop = false;
            _preserveAudioForNextCue = false;
            _liveReading = _preparedReading;
            _preparedBibleStyleChanged = false;
            UsePreparedMediaView();
            ResetPreviewStartOverride();
            _independentScenePreview = false;
            _previewAnimatedLogo = false;
            _preparedScene = null;
            _session.GoLive();
            SchedulePlayedSearchReset(cue);
            _isPaused = false;
            UpdateSessionLabels();
            SetStatus($"{(_outputWindow is null ? "Local" : "En pantalla")} (T-Bar): {cue.Title}");
        }
        else if (!committed)
        {
            UpdateSessionLabels();
            SetStatus("Transición manual cancelada; se conserva la salida actual.");
        }
    }

    private void ResetTBarUi()
    {
        _tBarActive = false;
        _tBarPreparedCue = null;
        UpdateTBarUi(0, active: false);
    }

    private void UpdateTBarUi(double percent, bool active)
    {
        if (ManualTBarSlider is null || TBarPercentText is null) return;
        _tBarUpdating = true;
        try
        {
            ManualTBarSlider.Value = Math.Clamp(percent, 0, 100);
            TBarPercentText.Text = $"{(int)Math.Round(percent)}%";
            TBarPercentText.Foreground = (Brush)FindResource(active ? "AccentTextBrush" : "MutedBrush");
        }
        finally { _tBarUpdating = false; }
    }
}
