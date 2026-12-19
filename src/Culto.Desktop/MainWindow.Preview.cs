using System.Windows;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private bool _preparedBibleStyleChanged;
    private bool _holdingBiblePreview;
    private bool _independentScenePreview;
    private bool _previewAnimatedLogo;
    private bool _previewLogoVaried;
    private bool IsPreviewingConfiguredAnimatedLogo => _previewAnimatedLogo && IsPreparedLogoScene
        && ConfiguredLogoOptions(_previewLogoVaried).IsAnimated;
    private bool PreviewFollowsOutput => !_independentScenePreview && _session.PreviewFollowsLive
        && !(_preparedBibleStyleChanged && _session.Prepared?.Kind == CueKind.Bible);
    private void RenderPreparedPreview()
    {
        var cue = WithYouTubeLayout(_session.Prepared);
        _preview.BibleStyle = _workspace.BibleStyle.Normalize();
        PreparedMediaCover.Cue = cue;
        if (IsPreviewingConfiguredAnimatedLogo)
        {
            _preview.LogoOptions = ConfiguredLogoOptions(_previewLogoVaried);
            _preview.ShowCue(null, blackout: false, hideText: true);
        }
        else
        {
            // Independent video previews use VLC's no-audio mode. Once on air,
            // mirror the output and release the extra decoder.
            var previewCue = cue is not null && IsOfrenda30Cue(cue) && !PreviewFollowsOutput
                ? CreateOfrenda30PreviewCue(cue.Id)
                : cue;
            _preview.ShowCue(previewCue is { YouTubeUrl: not null, Capture: null } ? new Cue { Kind = CueKind.Text, Title = previewCue.Title, Body = "YouTube\n" + previewCue.Title }
                : previewCue?.Kind is CueKind.Audio or CueKind.Note || (previewCue?.Kind is CueKind.Video or CueKind.WindowCapture or CueKind.BrowserSource && PreviewFollowsOutput) ? null
                : previewCue?.Kind == CueKind.PowerPoint ? PowerPointPreview(previewCue) : previewCue);
        }
        SyncPreviewSource();
    }

    private void FollowLivePreview()
    {
        _preparedScene = null;
        _independentScenePreview = false;
        _previewAnimatedLogo = false;
        _preparedBibleStyleChanged = false;
        _preparedReading = _liveReading;
        _session.FollowLive();
        RenderPreparedPreview();
    }

    private void FollowLivePreviewClick(object sender, RoutedEventArgs e) => FollowLivePreview();

    private void SyncPreviewSource()
    {
        if (!_ready) return;
        var following = PreviewFollowsOutput;
        // The prepared verse is already visible. Keep it during the dissolve
        // so following live cannot briefly bring the previous verse back.
        _holdingBiblePreview = following && _session.Prepared?.Kind == CueKind.Bible
            && !_session.IsBlackout && !_session.IsTextHidden && _output?.IsTransitioning == true
            && _preview.DisplayedCue?.Id == _session.Prepared.Id;
        if (following && (_session.Prepared?.Kind is CueKind.Video or CueKind.WindowCapture or CueKind.BrowserSource
            || _preview.DisplayedCue?.Kind is CueKind.Video or CueKind.WindowCapture or CueKind.BrowserSource
            || _preview.ActiveAnimatedLogoView is not null)) _preview.ShowCue(null);
        var mediaCover = !following && _session.Prepared?.Kind == CueKind.Audio;
        PreviewHost.Visibility = (!following && !mediaCover) || _holdingBiblePreview ? Visibility.Visible : Visibility.Collapsed;
        PreparedMediaCover.Visibility = mediaCover ? Visibility.Visible : Visibility.Collapsed;
        PreviewLiveMonitor.Visibility = following && !_holdingBiblePreview ? Visibility.Visible : Visibility.Collapsed;
        FollowLiveButton.Visibility = !following && _output is not null ? Visibility.Visible : Visibility.Collapsed;
        PreparedTitleText.Text = following ? (_output is not null && _session.IsTextHidden && !_session.IsBlackout ? (_liveLogoVaried ? "Logos variados" : "Logo")
            : (_output is not null ? _session.Live?.Title : null) ?? "Sin salida")
            : _session.Prepared?.Title ?? "Sin contenido";
        PreviewLiveMonitor.SetLocalSource(following && !_holdingBiblePreview ? _output : null);
        if (following && _session.Live?.Kind == CueKind.PowerPoint && _powerPoint?.IsRunning == true
            && !_powerPointWaitingForTransition && !_session.IsBlackout && !_session.IsTextHidden)
        {
            PreviewLiveMonitor.SetMirrorSource(null);
            PreviewLiveMonitor.SetNativeSource(_powerPoint.Handle);
        }
        else
        {
            PreviewLiveMonitor.SetMirrorSource(null);
            PreviewLiveMonitor.SetNativeSource(IntPtr.Zero);
        }
        UpdatePlaybackOverlay();
        UpdatePreviewPlaybackUi();
        ApplyMonitorMediaView();
        UpdatePreviewViewer();
        UpdateNextTransitionIndicator();
        UpdatePreviewPagesControls();
    }

    private void PreviewPagePreviousClick(object sender, RoutedEventArgs e) => StepPreparedPage(-1);
    private void PreviewPageNextClick(object sender, RoutedEventArgs e) => StepPreparedPage(1);

    private void StepPreparedPage(int delta)
    {
        if (!_ready || !_session.MovePreparedPage(delta)) return;
        RenderPreparedPreview();
        UpdatePreviewPagesControls();
        UpdateUsabilityState();
    }
}
