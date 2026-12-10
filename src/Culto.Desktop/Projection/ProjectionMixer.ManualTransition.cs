using System;
using System.Windows;
using Culto.Core;

namespace Culto.Desktop.Projection;

internal sealed partial class ProjectionMixer
{
    private bool _manualTransition;
    private bool _manualAutoCompleting;
    private double _manualProgress;
    private double _manualFinishStartProgress;
    private double _manualFinishDurationMs;
    private Request? _manualPreviousVisible;

    public bool IsManualTransitionActive => _manualTransition;
    public double ManualTransitionProgress => _manualProgress;
    public event Action<double>? ManualTransitionProgressChanged;
    public event Action<bool>? ManualTransitionCompleted;

    /// <summary>
    /// Starts a live T-Bar manual transition to the prepared cue without auto-advancing.
    /// Visual and audio crossfade follow SetManualTransitionProgress(0..1) in real time.
    /// </summary>
    public bool BeginManualTransition(Cue cue)
    {
        if (_disposed || cue is null) return false;
        if (_manualTransition && !_manualAutoCompleting && _currentCue?.Id == cue.Id && _blend is not null)
            return true;
        if (_manualTransition) CancelManualTransition();
        if (_blend is not null) FinishBlend();
        CancelLoading();
        FinishAudioBlend();

        _manualPreviousVisible = _visible;
        _manualTransition = true;
        _manualAutoCompleting = false;
        _manualProgress = 0;

        var request = Capture(cue, false, false, false);
        // Manual T-Bar requires deterministic 0..1 visual scrubbing; Cut/Move map smoothly to Dissolve/Slide.
        var manualOptions = request.Options.Kind switch
        {
            "Cut" => request.Options with { Kind = "Dissolve" },
            "Move" => request.Options with { Kind = "Slide" },
            _ => request.Options
        };
        request = request with { Options = manualOptions, ExitLogoOptions = null };

        Load(request);
        if (_blend is null && _loading is null)
        {
            _manualTransition = false;
            _manualPreviousVisible = null;
            return false;
        }
        if (_blend is not null && _outgoing is not null)
        {
            _visualEngine.Apply(_outgoing, _current, 0, ActualWidth, ActualHeight, _blend.Options, BackgroundImagePath);
            ApplyVolumes();
        }
        return true;
    }

    public void SetManualTransitionProgress(double progress)
    {
        if (_disposed || !_manualTransition) return;
        _manualAutoCompleting = false;
        _manualProgress = Math.Clamp(progress, 0, 1);
        if (_blend is not null && _outgoing is not null)
        {
            _visualEngine.Apply(_outgoing, _current, _manualProgress, ActualWidth, ActualHeight, _blend.Options, BackgroundImagePath);
            ApplyVolumes();
        }
        else if (_loading is not null)
        {
            Tick();
        }
    }

    public void CommitManualTransition(bool immediate = false)
    {
        if (_disposed || !_manualTransition) return;
        if (_blend is null)
        {
            // Still loading: switch from manual hold into automatic completion once ready.
            _manualAutoCompleting = true;
            _manualFinishStartProgress = _manualProgress;
            _manualFinishDurationMs = immediate ? 0 : Math.Max(150, (1 - _manualProgress) * Math.Max(250, _loading?.Options.DurationMilliseconds ?? 300));
            _clock.Restart();
            _timer.Start();
            return;
        }
        if (immediate || _manualProgress >= 0.96)
        {
            _manualProgress = 1;
            _visualEngine.Apply(_outgoing!, _current, 1, ActualWidth, ActualHeight, _blend.Options, BackgroundImagePath);
            FinishBlend();
            return;
        }
        _manualAutoCompleting = true;
        _manualFinishStartProgress = _manualProgress;
        _manualFinishDurationMs = Math.Max(150, (1 - _manualProgress) * Math.Max(250, _blend.Options.DurationMilliseconds));
        _clock.Restart();
        _timer.Start();
    }

    public void CancelManualTransition()
    {
        if (_disposed || !_manualTransition) return;
        _manualTransition = false;
        _manualAutoCompleting = false;
        _manualProgress = 0;

        if (_loading is not null)
        {
            CancelLoading();
            _visible = _manualPreviousVisible ?? _visible;
            _blackout = DisplayedBlackout;
            _hidden = DisplayedHidden;
            _manualPreviousVisible = null;
            ApplyVolumes();
            ManualTransitionCompleted?.Invoke(false);
            return;
        }

        if (_blend is not null && _outgoing is not null)
        {
            var tentative = _current;
            var original = _outgoing;
            var originalCue = _outgoingCue;
            _visualEngine.Reset(original, tentative);
            _blend = null;
            _outgoing = null;
            _outgoingCue = null;
            _current = original;
            _currentCue = originalCue;
            _visible = _manualPreviousVisible;
            _manualPreviousVisible = null;
            _blackout = DisplayedBlackout;
            _hidden = DisplayedHidden;
            ResetVisual(_current);
            Children.Remove(tentative);
            Retire(tentative);
            _timer.Stop();
            ApplyVolumes();
            if (_audioBlend is not null || _cathedralTails.Count > 0) _timer.Start();
            ManualTransitionCompleted?.Invoke(false);
        }
        else
        {
            _manualPreviousVisible = null;
            ManualTransitionCompleted?.Invoke(false);
        }
    }
}
