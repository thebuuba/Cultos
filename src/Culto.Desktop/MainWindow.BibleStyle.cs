using System.Windows;
using Culto.Core;
using Culto.Desktop.Dialogs;

namespace Culto.Desktop;

public partial class MainWindow
{
    private bool _updatingOpenBibleToggle;

    private void SyncOpenBibleToggle()
    {
        if (OpenBibleModeToggle is null) return;
        _updatingOpenBibleToggle = true;
        try { OpenBibleModeToggle.IsChecked = _workspace.BibleStyle.OpenBibleMode; }
        finally { _updatingOpenBibleToggle = false; }
    }

    private void OpenBibleModeToggleClick(object sender, RoutedEventArgs e)
    {
        if (!_ready || _updatingOpenBibleToggle) return;
        var enabled = OpenBibleModeToggle.IsChecked == true;
        var next = (_workspace.BibleStyle with { OpenBibleMode = enabled }).Normalize();
        if (!ApplyBibleStyle(next))
        {
            SyncOpenBibleToggle();
            return;
        }
        if (_output is not null) _output.BibleStyle = next;
        SetStatus(enabled ? "Modo Biblia abierta activado." : "Modo Biblia abierta desactivado.");
    }

    private Cue? EnrichBiblePageContext(Cue? cue)
    {
        if (cue?.Kind == CueKind.Bible && cue.BiblePage is null && _bible is not null)
            cue.BiblePage = _bible.TryBuildPageContextFromReference(cue.Reference);
        return cue;
    }

    private void BibleStyleClick(object sender, RoutedEventArgs e)
    {
        var example = _session.Prepared?.Kind == CueKind.Bible ? _session.Prepared
            : (BibleResults.SelectedItem as BibleResult)?.Cue ?? (_bibleReading is { Count: > 0 } ? _bibleReading[0] : null)
                ?? new Cue { Kind = CueKind.Bible, Title = "Vista previa", Body = "Texto bíblico", Reference = "Referencia", Version = "Biblia" };
        EnrichBiblePageContext(example);
        var dialog = new BibleStyleDialog(_workspace.BibleStyle, example, _workspace.Transitions)
        { Owner = this, PersistStyle = ApplyBibleStyle };
        dialog.ShowDialog();
    }

    private bool ApplyBibleStyle(BibleVisualStyle style)
    {
        var previous = _workspace.BibleStyle;
        var next = style.Normalize();
        _workspace.BibleStyle = next;
        if (!SaveWorkspace()) { _workspace.BibleStyle = previous; return false; }
        SyncOpenBibleToggle();
        _preview.BibleStyle = next.Normalize();
        if (_session.Prepared?.Kind == CueKind.Bible)
        {
            _preparedBibleStyleChanged = true;
            RenderPreparedPreview();
        }
        UpdateNextTransitionIndicator();
        SetStatus("Estilo de la Biblia guardado.");
        return true;
    }

    private void ShowLiveCue()
    {
        ObserveVideoListProjection();
        QueueLiveCue();
    }

    private void ShowLiveCueCore(TransitionOptions transitions, BibleVisualStyle bibleStyle, bool useSeparateBibleEntry = false, Action? onPresented = null)
    {
        if (_output is null) { onPresented?.Invoke(); return; }
        var preserve = _preserveAudioForNextCue;
        _preserveAudioForNextCue = false;
        var pendingStart = _pendingLiveStartTimeSeconds;
        _pendingLiveStartTimeSeconds = null;
        var cue = ApplyPendingStartTime(EnrichBiblePageContext(WithYouTubeLayout(_session.Live)), pendingStart);
        BeginParkPowerPointOutput(() =>
        {
            if (_closing || _output is null) return;
            _output.BibleStyle = bibleStyle;
            _output.Transitions = transitions;
            _output.UseSeparateBibleEntryTransition = useSeparateBibleEntry;
            _output.BackgroundImagePath = CurrentBackgroundPath;
            _output.LogoOptions = ActiveLiveLogoOptions;
            var resolvedCue = cue;
            if (resolvedCue?.Kind == CueKind.PowerPoint && _powerPointEntryFrame is { } frame) resolvedCue = frame;
            if (_session.IsTextHidden && !_session.IsBlackout && _logoSlides.IsRunning)
            {
                if (_preserveAudioForBackdrop) _output.TransitionVisual(resolvedCue, false, true);
                else _output.TransitionToBackdrop(resolvedCue, false, true);
                _logoAwaitingOutput = false;
            }
            else if (_session.IsBlackout || _session.IsTextHidden)
            {
                if (_preserveAudioForBackdrop) _output.TransitionVisual(resolvedCue, _session.IsBlackout, _session.IsTextHidden);
                else _output.ShowCue(resolvedCue, _session.IsBlackout, _session.IsTextHidden);
            }
            else if (resolvedCue is not null && preserve)
            {
                _output.TransitionVisual(resolvedCue);
            }
            else if (resolvedCue is not null) _output.TransitionTo(resolvedCue);
            else _output.ShowCue(resolvedCue);
            if (_session.Live?.Kind == CueKind.PowerPoint) ShowPowerPointOutput();
            onPresented?.Invoke();
        });
    }
}
