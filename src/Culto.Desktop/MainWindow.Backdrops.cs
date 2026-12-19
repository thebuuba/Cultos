using System.Windows;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private void ChurchBackgroundClick(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift) ShowLogoPreservingAudio();
        else ShowLogo();
    }
    private void BlackBackgroundClick(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift) ShowBlackPreservingAudio();
        else ShowBlackBackdrop();
    }

    private void ShowBlackBackdrop()
    {
        _preserveAudioForBackdrop = false;
        ShowBlackBackdropCore();
    }
    private void ShowBlackBackdropCore()
    {
        if (!EnsureOutput()) return;
        if (_session.IsBlackout) _session.RestoreContent();
        else _session.ShowBlackout();
        ApplyBackdropTransition();
    }

    private void ApplyBackdropTransition(bool logoSlideCycle = false)
    {
        _youTubeLinkProjection?.Cancel();
        _preserveAudioForNextCue = false;
        if (_pendingCuePlayback.IsPending)
        {
            _pendingCuePlayback.SetPaused(true);
            _isPaused = true;
            if (!_pendingCuePlayback.IsPresented)
            {
                var token = _pendingCuePlayback.Token;
                FadePowerPointOut(() => CommitPendingCue(token), _pendingCuePlayback.Transitions.AudioFadeOutMilliseconds);
                return;
            }
        }
        var logoOptions = ActiveLiveLogoOptions;
        var resolved = ResolveTransitionFor(_session.Live, blackout: _session.IsBlackout, logo: _session.IsTextHidden && !_session.IsBlackout, logoOptionsOverride: logoOptions);
        var transitions = resolved.Options;
        var separateBibleEntry = resolved.IsBibleEntry;
        if (logoSlideCycle && _sceneTransitionOverride is null && _logoSlides.IsRunning && _session.IsTextHidden && !_session.IsBlackout)
        {
            transitions = transitions with { Kind = "Dissolve", DurationMilliseconds = logoOptions.TransitionMilliseconds };
            separateBibleEntry = false;
        }
        FadePowerPointOut(() => ApplyBackdropTransitionCore(transitions, separateBibleEntry), transitions.AudioFadeOutMilliseconds);
    }

    private void ApplyBackdropTransitionCore(TransitionOptions transitions, bool useSeparateBibleEntry = false)
    {
        string? presentationError = null;
        BeginParkPowerPointOutput(
            afterParked: () =>
            {
                if (_closing || _output is null) return;
                if (_powerPoint?.IsRunning == true) PowerPointPauseButton.Content = "Continuar";
                _output.BackgroundImagePath = CurrentBackgroundPath;
                _output.LogoOptions = ActiveLiveLogoOptions;
                _output.Transitions = transitions;
                _output.UseSeparateBibleEntryTransition = useSeparateBibleEntry;
                var backdropCue = WithYouTubeLayout(_session.Live);
                if (backdropCue?.Kind == CueKind.PowerPoint && _powerPointEntryFrame is { } frame)
                    backdropCue = frame;
                if (!_session.IsBlackout && !_session.IsTextHidden && backdropCue?.Kind == CueKind.WindowCapture)
                {
                    UpdateBrowserCaptureCompatibility();
                    EnsureCapturedBrowsersBehindConsole();
                }
                if (_preserveAudioForBackdrop)
                    _output.TransitionVisual(backdropCue, _session.IsBlackout, _session.IsTextHidden);
                else _output.TransitionToBackdrop(backdropCue, _session.IsBlackout, _session.IsTextHidden);
                if (_session.Live?.Kind == CueKind.PowerPoint && !_session.IsBlackout && !_session.IsTextHidden) ShowPowerPointOutput();
                _logoAwaitingOutput = false;
                _isPaused = _output.HasBackgroundMedia ? _output.IsPaused
                    : _session.Live?.Kind != CueKind.WindowCapture || _session.IsBlackout || _session.IsTextHidden;
                UpdateSessionLabels();
                SetStatus(presentationError ?? (_session.IsBlackout ? "Fondo negro" : _session.IsTextHidden ? (_liveLogoVaried ? "Logos variados" : "Logo")
                    : _isPaused ? "Contenido restaurado; reproducción pausada." : "Contenido restaurado."), presentationError is not null);
            },
            onError: err => presentationError = err);
    }
}
