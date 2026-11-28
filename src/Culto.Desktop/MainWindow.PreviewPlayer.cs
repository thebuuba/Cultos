using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private bool _previewScrubbing;
    private bool _previewStartOverridden;
    private double _previewStartSeconds;
    private double? _pendingLiveStartTimeSeconds;
    private bool? _previewOverlayVisible;

    private bool HasIndependentPreviewVideo => !PreviewFollowsOutput
        && _session.Prepared?.Kind == CueKind.Video
        && _preview is not null;

    private void InitializePreviewPlayerControls()
    {
        if (PreviewPositionSlider is null || PreviewMediaPlaybackPanel is null) return;
        Services.SeekSliderDrag.Attach(PreviewPositionSlider);
        PreviewPositionSlider.IsMoveToPointEnabled = true;
        PreviewPositionSlider.SmallChange = .01;
        PreviewPositionSlider.LargeChange = .1;
        PreviewSeekHint.PlacementTarget = PreviewPositionSlider;
        ToolTipService.SetIsEnabled(PreviewPositionSlider, false);
        UpdatePlayButton(PreviewPauseButton, false, preview: true);

        void SetScrubbing(bool value)
        {
            _previewScrubbing = value;
            if (value) UpdatePreviewPlaybackOverlay();
            else DeferPlaybackOverlayUpdate();
        }

        PreviewPositionSlider.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            SetScrubbing(true);
            if (e.Handled && !PreviewPositionSlider.IsMouseCaptureWithin) PreviewPositionSlider.CaptureMouse();
        }), true);
        PreviewPositionSlider.AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) =>
        {
            if (_previewScrubbing) SeekPreviewFromSlider();
            SetScrubbing(false);
            if (PreviewPositionSlider.IsMouseCaptured) PreviewPositionSlider.ReleaseMouseCapture();
        }), true);
        PreviewPositionSlider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => SetScrubbing(true)));
        PreviewPositionSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, e) =>
        {
            if (_previewScrubbing && !e.Canceled) SeekPreviewFromSlider();
            SetScrubbing(false);
        }));
        PreviewPositionSlider.LostMouseCapture += (_, _) => { if (!PreviewPositionSlider.IsMouseCaptureWithin) SetScrubbing(false); };
        PreviewPositionSlider.PreviewKeyDown += (_, e) => { if (IsSeekKey(e.Key)) SetScrubbing(true); };
        PreviewPositionSlider.PreviewKeyUp += (_, e) => { if (IsSeekKey(e.Key)) { SeekPreviewFromSlider(); SetScrubbing(false); } };
        PreviewPositionSlider.LostKeyboardFocus += (_, _) => { if (!PreviewPositionSlider.IsMouseCaptureWithin) SetScrubbing(false); };
        PreviewPositionSlider.ValueChanged += (_, _) =>
        {
            if (_previewScrubbing)
            {
                var duration = _preview?.Duration ?? 0;
                PreviewTimeText.Text = FormatTime(PreviewPositionSlider.Value * duration);
            }
        };

        PreviewMediaPlaybackPanel.GotMouseCapture += (_, _) => UpdatePreviewPlaybackOverlay();
        PreviewMediaPlaybackPanel.LostMouseCapture += (_, _) => DeferPlaybackOverlayUpdate();
    }

    private void PreviewSeekMouseMove(object sender, MouseEventArgs e)
    {
        var duration = _preview?.Duration ?? 0;
        if (!PreviewPositionSlider.IsEnabled || duration <= 0) { PreviewSeekHint.IsOpen = false; return; }
        var x = e.GetPosition(PreviewPositionSlider).X;
        var fraction = Math.Clamp((x - 12) / Math.Max(1, PreviewPositionSlider.ActualWidth - 24), 0, 1);
        PreviewSeekHintText.Text = FormatTime(duration * fraction);
        PreviewSeekHint.HorizontalOffset = Math.Clamp(x - 18, 0, Math.Max(0, PreviewPositionSlider.ActualWidth - 36));
        PreviewSeekHint.IsOpen = true;
    }

    private void PreviewSeekMouseLeave(object sender, MouseEventArgs e) => PreviewSeekHint.IsOpen = false;

    private void PreviewPauseClick(object sender, RoutedEventArgs e)
    {
        if (!HasIndependentPreviewVideo) return;
        _preview.SetPaused(!_preview.IsPaused);
        UpdatePreviewPlaybackUi();
        UpdatePreviewViewer();
    }

    private void PreviewSkipBackClick(object sender, RoutedEventArgs e) => SkipPreparedPreview(-10);
    private void PreviewSkipForwardClick(object sender, RoutedEventArgs e) => SkipPreparedPreview(10);

    private void SkipPreparedPreview(double seconds)
    {
        if (!HasIndependentPreviewVideo || _preview.Duration <= 0) return;
        var baseSeconds = _preview.IsPaused && _previewStartOverridden && Math.Abs(_preview.Position - _previewStartSeconds) > 1.5
            ? _previewStartSeconds : _preview.Position;
        var target = Math.Clamp(baseSeconds + seconds, 0, _preview.Duration);
        SeekPreviewToFraction(target / _preview.Duration);
    }

    private void PreviewResetStartClick(object sender, RoutedEventArgs e)
    {
        if (!HasIndependentPreviewVideo) return;
        _preview.Seek(0);
        ResetPreviewStartOverride();
        SetStatus("Vista previa en 0:00 · al proyectar comenzará desde el principio.");
    }

    private void SeekPreviewFromSlider()
    {
        if (!HasIndependentPreviewVideo || _preview.Duration <= 0) return;
        SeekPreviewToFraction(PreviewPositionSlider.Value);
    }

    private void SeekPreviewToFraction(double fraction)
    {
        if (!HasIndependentPreviewVideo || _preview.Duration <= 0) return;
        fraction = Math.Clamp(fraction, 0, 1);
        _preview.Seek(fraction);
        var seconds = _preview.Duration * fraction;
        MarkPreviewStartOverride(seconds);
        UpdatePreviewViewer();
    }

    private void MarkPreviewStartOverride(double seconds)
    {
        if (double.IsFinite(seconds) && seconds > 0.25)
        {
            _previewStartOverridden = true;
            _previewStartSeconds = seconds;
            SetStatus($"Inicio en vista previa: {FormatTime(seconds)} · al pulsar Proyectar empezará desde aquí.");
        }
        else
        {
            _previewStartOverridden = false;
            _previewStartSeconds = 0;
        }
        UpdatePreviewPlaybackUi();
    }

    private void ResetPreviewStartOverride()
    {
        _previewStartOverridden = false;
        _previewStartSeconds = 0;
        UpdatePreviewPlaybackUi();
    }

    private double? CapturePreparedStartTimeSeconds(Cue? cue, bool clearAfterCapture = true)
    {
        if (cue is not { Kind: CueKind.Video } || PreviewFollowsOutput || !_previewStartOverridden) return null;
        double position = _previewStartSeconds;
        if (_preview is not null && _preview.HasLoadedMedia && _preview.Duration > 0 && _preview.Position > 0.25)
        {
            position = _preview.IsPaused && _previewStartSeconds > 0.25 && Math.Abs(_preview.Position - _previewStartSeconds) > 1.5
                ? _previewStartSeconds
                : _preview.Position;
        }
        if (clearAfterCapture)
        {
            _previewStartOverridden = false;
            _previewStartSeconds = 0;
            UpdatePreviewPlaybackUi();
        }
        return double.IsFinite(position) && position > 0.25 ? position : null;
    }

    private Cue? ApplyPendingStartTime(Cue? cue, double? startTimeSeconds)
    {
        if (cue is null || startTimeSeconds is not > 0.25) return cue;
        var copy = cue.Copy();
        copy.StartTimeSeconds = startTimeSeconds;
        return copy;
    }

    private void UpdatePreviewPlaybackUi()
    {
        if (PreviewMediaPlaybackPanel is null || PreviewStartIndicator is null) return;
        if (!HasIndependentPreviewVideo)
        {
            PreviewStartIndicator.Visibility = Visibility.Collapsed;
            ShowPreviewPlaybackOverlay(false);
            PreviewMediaPlaybackPanel.Visibility = Visibility.Collapsed;
            return;
        }

        PreviewMediaPlaybackPanel.Visibility = Visibility.Visible;
        var duration = _preview.Duration;
        var position = _preview.Position;
        if (_previewStartOverridden && !_previewScrubbing && !_preview.IsPaused && position > 0.25)
            _previewStartSeconds = position;

        var shownPosition = _preview.IsPaused && _previewStartOverridden && Math.Abs(position - _previewStartSeconds) > 1.5
            ? _previewStartSeconds : position;

        PreviewPositionSlider.IsEnabled = duration > 0;
        PreviewDurationText.Text = FormatTime(duration);
        if (!_previewScrubbing && !PreviewPositionSlider.IsMouseCaptureWithin)
        {
            PreviewTimeText.Text = FormatTime(shownPosition);
            PreviewPositionSlider.Value = duration > 0 ? Math.Clamp(shownPosition / duration, 0, 1) : 0;
        }
        UpdatePlayButton(PreviewPauseButton, _preview.IsPaused, preview: true);

        var hasStartPoint = _previewStartOverridden && _previewStartSeconds > 0.25;
        PreviewStartIndicator.Visibility = hasStartPoint ? Visibility.Visible : Visibility.Collapsed;
        PreviewResetStartButton.Visibility = hasStartPoint ? Visibility.Visible : Visibility.Collapsed;
        if (hasStartPoint)
            PreviewStartIndicatorText.Text = "Inicio: " + FormatTime(_previewStartSeconds);

        UpdatePreviewPlaybackOverlay();
    }

    private void UpdatePreviewPlaybackOverlay()
    {
        if (PreviewMediaPlaybackPanel is null) return;
        if (!HasIndependentPreviewVideo) { ShowPreviewPlaybackOverlay(false); return; }
        var held = _previewScrubbing || PreviewMediaPlaybackPanel.IsMouseCaptureWithin
            || (PreviewMediaPlaybackPanel.IsKeyboardFocusWithin && InputManager.Current.MostRecentInputDevice is KeyboardDevice);
        ShowPreviewPlaybackOverlay(held || PreviewViewport?.IsMouseOver == true);
    }

    private void ShowPreviewPlaybackOverlay(bool visible)
    {
        if (PreviewMediaPlaybackPanel is null) return;
        visible &= HasIndependentPreviewVideo;
        if (!visible) PreviewSeekHint.IsOpen = false;
        PreviewMediaPlaybackPanel.IsHitTestVisible = visible;
        if (_previewOverlayVisible == visible) return;
        _previewOverlayVisible = visible;
        UiMotion.Fade(PreviewMediaPlaybackPanel, visible ? 1 : 0);
    }
}
