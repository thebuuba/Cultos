using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Culto.Core;
using LibVLCSharp.Shared;

namespace Culto.Desktop.Projection;

// Preview and HDMI draw one compositor. An optional live media child can stay
// behind foreground cues; replacing it overlaps only the two media sources.
internal sealed partial class ProjectionMixer : Grid, IDisposable
{
    private sealed record Request(Cue? Cue, bool Blackout, bool Hidden, bool PauseAfter,
        TransitionOptions Options, BibleVisualStyle Style, string? Background, LogoPlaybackOptions LogoOptions, bool ReusedLiveMedia = false, bool PreserveAudio = false, bool AudioOnly = false, string SystemTransition = "Dissolve", bool IsBibleEntry = false, LogoPlaybackOptions? ExitLogoOptions = null);
    private readonly VSyncFrameLoop _timer;
    private readonly Stopwatch _clock = new();
    private readonly Stopwatch _audioClock = new();
    private ProjectionSurface? _audioOutgoing;
    private TransitionOptions? _audioBlend;
    private readonly List<Task> _retired = [];
    private readonly Func<LibVLC> _engineFactory;
    private readonly LayerSourcePool _layerPool;
    private Task<LibVLC>? _initialization;
    private LibVLC? _vlc;
    private ProjectionSurface _current;
    private ProjectionSurface? _incoming, _outgoing, _retained, _background;
    private readonly List<(string StyleId, ProjectionSurface Surface)> _warmLogoSurfaces = [];
    private const int MaxWarmLogoSurfaces = 2;
    private DispatcherTimer? _warmLogoTimer;
    private Cue? _currentCue, _outgoingCue, _retainedCue, _backgroundCue;
    private Request? _loading, _blend, _queued, _visible;
    private int _volume = 80;
    private bool _sceneAnimationsPending;
    private bool _foregroundAudioReplaced, _outgoingAudioReplaced;
    private bool _loop, _disposed, _desiredPause, _pauseImmediately, _blackout, _hidden;
    private TransitionOptions _options = new(), _appliedOptions = new();
    private BibleVisualStyle _style = new();
    private LogoPlaybackOptions _logoOptions = new();
    private readonly TransitionVisualEngine _visualEngine = new();
    public event Action<string>? PlaybackError;

    public ProjectionMixer(Func<LibVLC>? engineFactory = null)
    {
        _engineFactory = engineFactory ?? ProjectionSurface.CreatePlaybackEngine;
        Background = Brushes.Black; ClipToBounds = true;
        _layerPool = new LayerSourcePool(() => _vlc ?? throw new InvalidOperationException("El reproductor todavía se está preparando."));
        _layerPool.PlaybackError += message => PlaybackError?.Invoke(message);
        Panel.SetZIndex(_layerPool.Depot, -1000); Children.Add(_layerPool.Depot);
        _current = CreateSurface(); Children.Add(_current);
        Panel.SetZIndex(_visualEngine.OverlayRoot, 950); Children.Add(_visualEngine.OverlayRoot);
        _timer = new VSyncFrameLoop(Tick);
        Loaded += (_, _) => { WarmLiveMove(); ScheduleWarmAnimatedLogo(); };
    }

    public ProjectionSurface ActiveSurface => _foregroundAudioReplaced && BackgroundSurface is { } audio ? audio
        : _visible is { } visible && ShowsMedia(visible) && _current.HasLoadedMedia ? _current
        : BackgroundSurface ?? (_retained is not null && (_blackout || _hidden) ? _retained : _current);
    private ProjectionSurface? BackgroundSurface => _background is { HasEnded: false } ? _background : (KeepOutgoingMedia ? _outgoing : null);
    public bool HasBackgroundMedia => BackgroundSurface is not null;
    public Cue? RetainedMediaCue => (_background is { HasEnded: false } ? _backgroundCue
        : KeepOutgoingMedia ? _outgoingCue : null)
        is { } cue ? cue.Copy() : null;
    public Cue? AudioCue => BackgroundSurface?.AudioCue ?? (_current.HasLoadedMedia && !_current.HasEnded ? _current.AudioCue : null);
    public Cue? DisplayedCue => _currentCue;
    public TransitionOptions PresentedTransitions => _appliedOptions with { };
    public bool IsTransitioning => _loading is not null || _blend is not null || _queued is not null || _audioBlend is not null || _current.IsTransitioning;
    public bool IsPreparingPlaybackEngine => !_disposed && _initialization is { IsCompleted: false };
    public bool IsPlaying => !_disposed && ActiveSurface.IsPlaying;
    public bool IsPaused => _transportPaused ?? (_disposed || (HasBackgroundMedia ? ActiveSurface.IsPaused : _queued is { } queued
        ? queued.PauseAfter || queued.Blackout || queued.Hidden
        : _desiredPause || _blackout || _hidden || (!IsTransitioning && _current.IsPaused)));
    public bool DisplayedBlackout => _visible?.Blackout == true;
    public bool DisplayedHidden => _visible?.Hidden == true;
    public double Position => ActiveSurface.Position;
    public double Duration => ActiveSurface.Duration;
    public int Volume { get => _volume; set { _volume = Math.Clamp(value, 0, 100); ApplyVolumes(); } }
    public bool Loop
    {
        get => _loop;
        set { _loop = value; foreach (var surface in Surfaces()) surface.Loop = value; }
    }
    public string? BackgroundImagePath { get; set; }
    public LogoPlaybackOptions LogoOptions
    {
        get => _logoOptions with { };
        set
        {
            _logoOptions = (value ?? new()).Normalize();
            ScheduleWarmAnimatedLogo();
        }
    }
    public AnimatedLogoView? ActiveAnimatedLogoView => _current.ActiveAnimatedLogoView;
    public TransitionOptions Transitions { get => _options with { }; set { _options = (value ?? new()).Normalize(); WarmLiveMove(); } }
    public bool UseSeparateBibleEntryTransition { get; set; }
    public BibleVisualStyle BibleStyle { get => _style with { }; set => _style = (value ?? new()).Normalize(); }

    public void ReloadBrowserSource(Guid id) { foreach (var surface in Surfaces()) surface.ReloadBrowserSource(id); }

    public void RefreshWindowCapture() { foreach(var surface in Surfaces())surface.RefreshWindowCapture(); }

    private IEnumerable<ProjectionSurface> Surfaces() => new[] { _current, _incoming, _outgoing, _retained, _background, _audioOutgoing }
        .Concat(_warmLogoSurfaces.Select(item => item.Surface))
        .OfType<ProjectionSurface>().Distinct();
    private ProjectionSurface CreateSurface()
    {
        var surface = new ProjectionSurface(sharedVlc: () => _vlc ?? throw new InvalidOperationException("El reproductor todavía se está preparando."), layers: _layerPool, smoothAudio: true)
        {
            DeferSceneAnimations = true, Volume = 0, Loop = _loop, MediaFill = _mediaFill, MediaZoom = _mediaZoom,
            Transitions = new TransitionOptions { Kind = "Cut", AudioFadeOutMilliseconds = 0, AudioFadeInMilliseconds = 0 }
        };
        surface.PlaybackError += message => SurfaceFailed(surface, message);
        return surface;
    }
    private Request Capture(Cue? cue, bool blackout, bool hidden, bool pauseAfter)
    {
        // A live window has no operator pause transport. Revealing its retained
        // capture must resume frames/audio automatically; files keep paused restore.
        if (cue?.Kind is CueKind.WindowCapture or CueKind.BrowserSource && !blackout && !hidden) pauseAfter = false;
        var options = _options.Normalize();
        var logoOptions = _logoOptions.Normalize();
        bool alreadyOnBible = _currentCue?.Kind == CueKind.Bible && !DisplayedBlackout && !DisplayedHidden;
        bool separateBibleEntry = UseSeparateBibleEntryTransition && !alreadyOnBible && !blackout && !hidden
            && cue?.Kind == CueKind.Bible && !pauseAfter;
        LogoPlaybackOptions? exitLogoOptions = !_manualTransition && !hidden && !blackout && _blend is null && options.Kind != "Cut"
            && _visible is { Hidden: true, Blackout: false, AudioOnly: false } visibleLogo
            && visibleLogo.LogoOptions.IsAnimated && visibleLogo.LogoOptions.UseAnimatedExit
            && _current.ActiveAnimatedLogoView is not null
            ? visibleLogo.LogoOptions.Normalize()
            : null;
        if (hidden && !blackout && logoOptions.IsAnimated)
            options = options with { Kind = "Dissolve", DurationMilliseconds = logoOptions.EffectiveEntranceMilliseconds };
        else if (exitLogoOptions is not null)
            options = options with { Kind = "Dissolve", DurationMilliseconds = exitLogoOptions.ExitMilliseconds };
        else if (cue?.Kind == CueKind.Bible && !pauseAfter && _style.OpenBibleMode)
        {
            bool alreadyOpenBible = alreadyOnBible && _visible?.Style.OpenBibleMode == true;
            options = alreadyOpenBible
                ? options with { Kind = "Cut", DurationMilliseconds = 0 }
                : separateBibleEntry
                    ? options
                    : options.Kind == "Cut" ? options : options with { Kind = "Dissolve", DurationMilliseconds = Math.Min(options.DurationMilliseconds, 320) };
        }
        else if (cue?.Kind == CueKind.Bible && !pauseAfter && !separateBibleEntry && (_style.Transition != "System" || _style.UsesTextTransition))
            options = options with { Kind = _style.UsesTextTransition ? "Cut" : _style.Transition, DurationMilliseconds = _style.TransitionMilliseconds };
        if (options.Kind != "Cut" && _current.SceneExitDuration > options.DurationMilliseconds)
            options = options with { DurationMilliseconds = _current.SceneExitDuration };
        return new(cue is null ? null : cue.Copy(), blackout, hidden, pauseAfter, options, _style.Normalize(), BackgroundImagePath, logoOptions, SystemTransition: _options.Kind, IsBibleEntry: separateBibleEntry, ExitLogoOptions: exitLogoOptions);
    }
    private static bool UsesAnimatedLogoEntrance(Request request) =>
        request.Hidden && !request.Blackout && !request.AudioOnly && request.LogoOptions.IsAnimated;
    private static bool UsesAnimatedLogoExit(Request request) =>
        !request.AudioOnly && request.ExitLogoOptions is not null;
    private static bool SameMedia(Cue? first, Cue? second) => first is not null && second is not null
        && first.Id == second.Id && first.Kind == second.Kind && first.FilePath == second.FilePath && first.Capture == second.Capture && first.Browser == second.Browser
        && second.StartTimeSeconds is not > 0.25
        && (first.Kind != CueKind.Scene || System.Text.Json.JsonSerializer.Serialize(first.Scene) == System.Text.Json.JsonSerializer.Serialize(second.Scene));
    private static bool IsMedia(Cue? cue) => cue?.Kind is CueKind.Video or CueKind.Audio or CueKind.WindowCapture or CueKind.BrowserSource
        || cue?.Scene?.Layers.Any(layer => layer.Visible && IsMedia(layer.Source)) == true;
    private static bool ShowsMedia(Request request) => !request.Blackout && !request.Hidden && IsMedia(request.Cue);
    private bool KeepOutgoingMedia => !_foregroundAudioReplaced && _blend is { } blend && (blend.PreserveAudio && _outgoingCue?.Kind is CueKind.Video or CueKind.Audio or CueKind.Scene) && !ShowsMedia(blend)
        && _outgoing is { HasLoadedMedia: true, HasEnded: false } && IsMedia(_outgoingCue);
    private static bool SameSource(Cue? first, Cue? second)
    {
        if (!IsMedia(first) || first!.Kind != second?.Kind) return false;
        if (first.Kind == CueKind.BrowserSource) return first.Browser is not null && first.Browser == second!.Browser;
        if (first.Kind == CueKind.WindowCapture) return first.Capture is { } source && second!.Capture is { } candidate
            // Browser titles change during playback; the exact window identity
            // and every effective capture/audio option still have to match.
            && source == candidate with { WindowTitle = source.WindowTitle };
        if (string.IsNullOrWhiteSpace(first.FilePath) || string.IsNullOrWhiteSpace(second!.FilePath)) return false;
        try { return StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(first.FilePath), Path.GetFullPath(second.FilePath)); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }
    private bool ReusesSource(Cue? first, Cue? second) => first?.Kind != CueKind.Scene
        && (SameMedia(first, second) || first?.Kind == CueKind.WindowCapture && SameSource(first, second));

    public void TransitionVisual(Cue? cue, bool blackout, bool hidden) =>
        Enqueue(Capture(cue, blackout, hidden, false) with { PreserveAudio = true });
    public void PlayAudioKeepingVisual(Cue cue)
    {
        if (cue.Kind is not (CueKind.Video or CueKind.Audio)) return;
        if (cue.Kind == CueKind.Video && _current.HasLoadedMedia && !_current.HasEnded && !DisplayedBlackout && !DisplayedHidden)
        {
            PlaybackError?.Invoke("Muestre primero una imagen, Biblia, logo o negro para conservarla al cambiar el audio.");
            return;
        }
        Enqueue(Capture(cue, false, false, false) with { PreserveAudio = true, AudioOnly = true });
    }
    public void StopBackgroundMedia()
    {
        CancelTransportFade();
        if (_disposed || !HasBackgroundMedia) return;
        // Finish the visual hand-off before releasing its preserved decoder.
        // A queued foreground change may continue, but cannot retain this audio.
        var queued = _queued;
        _queued = null;
        if (_loading?.AudioOnly == true) CancelLoading();
        if (_blend is not null) FinishBlend();
        ReleaseBackground();
        ReleaseRetained();
        FinishAudioBlend();
        StopCathedralTails();
        ApplyVolumes();
        if (queued is { AudioOnly: false }) Enqueue(queued with { PreserveAudio = false });
    }
    public void TransitionTo(Cue cue) => Enqueue(Capture(cue, false, false, false));
    public void TransitionToBackdrop(Cue? cue, bool blackout, bool hidden) => Enqueue(Capture(cue, blackout, hidden, true));

    public void PreparePlaybackEngine()
    {
        if (_disposed || _vlc is not null) return;
        // An unsuccessful speculative warmup must not consume the first real command.
        if (_initialization is { IsFaulted: true })
        {
            _ = _initialization.Exception;
            _initialization = null;
        }
        _initialization ??= Task.Run(_engineFactory);
    }

    private void Enqueue(Request request)
    {
        if (_disposed) return;
        if (_manualTransition) CancelManualTransition();
        // A visual-only change must retain a pause requested during its release.
        if (request.PreserveAudio && !ShowsMedia(request) && _transportPaused == true)
            SetPausedCore(true);
        CancelTransportFade();
        if (_loading is { } loading && request.Cue?.Kind is CueKind.Video or CueKind.Audio
            && SameMedia(loading.Cue, request.Cue) && loading.Cue?.Title == request.Cue.Title
            && loading.Blackout == request.Blackout && loading.Hidden == request.Hidden
            && loading.AudioOnly == request.AudioOnly && loading.PreserveAudio == request.PreserveAudio
            && loading.Options == request.Options && loading.Style == request.Style && loading.Background == request.Background && loading.SystemTransition == request.SystemTransition)
        {
            // Repeated projection of a loading file must not discard its decoder
            // and restart the wait for its first frame.
            SetPaused(request.PauseAfter);
            return;
        }
        if (_blend is not null)
        {
            if (!request.AudioOnly && (request.Options.Kind == "Cut" || UsesAnimatedLogoEntrance(_blend)))
            {
                // A cut (especially blackout) or interrupting an in-flight animated logo
                // entrance must take effect immediately instead of waiting for the long intro.
                _queued = null;
                FinishBlend(completeAnimatedLogo: request.Options.Kind == "Cut");
            }
            else
            {
                // Finish the brief visible blend; keep only the newest queued request.
                // No third decoder and no frozen snapshot when operators click rapidly.
                _queued = request;
                return;
            }
        }
        CancelLoading();
        FinishAudioBlend();
        Load(request);
    }

    private async void Load(Request request, bool retryEngine = true)
    {
        // EOF leaves a decoder loaded, but it is no longer live audio to preserve
        // or resume when a later foreground cue applies its playback intent.
        if (_background?.HasEnded == true) ReleaseBackground();
        _desiredPause = request.PauseAfter; _pauseImmediately = false;
        if (request.AudioOnly && request.Cue?.Kind == CueKind.Audio) _foregroundAudioReplaced = true;
        if (!request.AudioOnly) { _blackout = request.Blackout; _hidden = request.Hidden; }
        _appliedOptions = request.Options with { };
        // A capture can run for an entire service before the first local file.
        // Warm the engine now, without opening a decoder or changing its audio.
        if (_vlc is null && request.Cue?.Kind == CueKind.WindowCapture && !request.Blackout && !request.Hidden)
            PreparePlaybackEngine();
        if (_vlc is null && !request.Blackout && !request.Hidden && (request.Cue?.Kind is CueKind.Video or CueKind.Audio
            || request.Cue?.Scene?.Layers.Any(layer => layer.Source.Kind is CueKind.Video or CueKind.Audio) == true))
        {
            // libvlc_new may scan/load hundreds of native plugins on a cold install.
            // Keep that disk/native initialization off the WPF dispatcher.
            _loading = request;
            PreparePlaybackEngine();
            var initialization = _initialization!;
            try
            {
                var engine = await initialization;
                if (_disposed) return; // Dispose schedules cleanup of the pending engine.
                _vlc = engine;
                if (!ReferenceEquals(_loading, request)) return;
                _loading = null;
                request = request with { PauseAfter = _desiredPause };
            }
            catch (Exception error)
            {
                if (ReferenceEquals(_initialization, initialization)) _initialization = null;
                if (_disposed || !ReferenceEquals(_loading, request)) return;
                // Keep the first command if native initialization fails transiently,
                // including a warmup that fails after the operator has requested play.
                // Retry the engine once; invalid files never enter this path.
                if (retryEngine)
                {
                    Load(request with { PauseAfter = _desiredPause }, retryEngine: false);
                    return;
                }
                _loading = null; _desiredPause = ActiveSurface.IsPaused;
                _blackout = DisplayedBlackout; _hidden = DisplayedHidden;
                PlaybackError?.Invoke("No se pudo preparar el reproductor. " + error.Message + " La salida anterior se conserva.");
                return;
            }
        }
        ProjectionSurface? incoming = null;
        try
        {
            if (!request.AudioOnly && !request.Blackout && !request.Hidden && !DisplayedBlackout && !DisplayedHidden
                && ReusesSource(_currentCue, request.Cue) && _current.HasLoadedMedia)
            {
                // Selecting the current clip again must not reload it or jump to zero.
                Configure(_current, request);
                if (!request.PreserveAudio) { ReleaseBackground(); _foregroundAudioReplaced = false; }
                _currentCue = request.Cue; _visible = request;
                _current.SetPaused(request.PauseAfter);
                if (request.Cue?.Kind == CueKind.WindowCapture) _current.RefreshWindowCapture();
                ApplyVolumes();
                return;
            }
            bool reusedWarmLogo = false;
            incoming = !request.AudioOnly && ShowsMedia(request) && (ReusesSource(_backgroundCue, request.Cue) || SameSource(_backgroundCue, request.Cue)) ? _background : null;
            if (incoming is not null)
            {
                _background = null; _backgroundCue = null;
                request = request with { ReusedLiveMedia = true, PauseAfter = false };
                _desiredPause = false;
            }
            else if (UsesAnimatedLogoEntrance(request)
                && TryTakeWarmLogoSurface(request.LogoOptions.AnimatedStyle) is { } warmSurface)
            {
                incoming = warmSurface;
                reusedWarmLogo = true;
                incoming.IsHitTestVisible = true;
                incoming.Visibility = Visibility.Visible;
            }
            else
            {
                incoming = !request.Blackout && !request.Hidden && ReusesSource(_retainedCue, request.Cue)
                    && (_retainedCue?.Kind != CueKind.WindowCapture || _retained?.IsCaptureHealthy == true)
                    ? _retained : null;
                if (incoming is not null) { _retained = null; _retainedCue = null; }
                else
                {
                    if (!request.Blackout && !request.Hidden && _retainedCue?.Kind == CueKind.WindowCapture
                        && ReusesSource(_retainedCue, request.Cue))
                        ReleaseRetained();
                    incoming = CreateSurface();
                }
            }
            _loading = request; _incoming = incoming;
            Configure(incoming, request);
            if (!request.ReusedLiveMedia) incoming.Volume = 0;
            if (UsesAnimatedLogoEntrance(request))
            {
                // Animated logo enters transparently ("sin fondo") ABOVE the active outgoing scene.
                incoming.PrepareAnimatedLogoEntrance = true;
                Panel.SetZIndex(incoming, 100);
                if (!reusedWarmLogo) Children.Add(incoming);
            }
            else
            {
                // Incoming is under the opaque, still-moving outgoing surface.
                Panel.SetZIndex(incoming, 0);
                if (reusedWarmLogo) Panel.SetZIndex(incoming, 0);
                else Children.Insert(0, incoming);
            }
            if (request.AudioOnly) incoming.Opacity = 0;
            else
            {
                ResetVisual(incoming);
                if (UsesAnimatedLogoEntrance(request))
                {
                    incoming.SetMixVolume(_volume, 0, 0);
                    incoming.Opacity = 0;
                }
            }
            _clock.Restart(); _timer.Start();
            if (!request.ReusedLiveMedia) incoming.ShowCue(request.Cue, request.Blackout, request.Hidden);
            if (!ReferenceEquals(_incoming, incoming)) return; // Synchronous load error.
            if (!request.PauseAfter) incoming.SetPaused(false);
            Tick();
        }
        catch (Exception error)
        {
            if (_disposed) return;
            if (ReferenceEquals(_incoming, incoming)) CancelLoading();
            else if (incoming is not null)
            {
                Children.Remove(incoming);
                Retire(incoming);
            }
            _manualTransition = false;
            _manualAutoCompleting = false;
            _manualPreviousVisible = null;
            _desiredPause = ActiveSurface.IsPaused;
            _pauseImmediately = _desiredPause;
            _blackout = DisplayedBlackout;
            _hidden = DisplayedHidden;
            ApplyVolumes();
            PlaybackError?.Invoke("No se pudo cargar el contenido. " + error.Message + " La salida anterior se conserva.");
        }
    }

    private static void Configure(ProjectionSurface surface, Request request)
    {
        surface.BibleStyle = request.Style;
        surface.BackgroundImagePath = request.Background;
        surface.LogoOptions = request.LogoOptions;
        // The mixer owns timing; child surfaces must not run sequential envelopes.
        surface.Transitions = request.Options with { Kind = "Cut", AudioFadeOutMilliseconds = 0, AudioFadeInMilliseconds = 0 };
    }
    private bool IncomingReady(Request request, ProjectionSurface incoming) => UsesAnimatedLogoEntrance(request)
        ? incoming.IsAnimatedLogoReady
        : request.Blackout || request.Hidden
        || request.Cue?.Kind is not (CueKind.Video or CueKind.Audio or CueKind.WindowCapture or CueKind.BrowserSource or CueKind.Scene)
        || (request.Cue.Kind is CueKind.Video or CueKind.WindowCapture or CueKind.BrowserSource or CueKind.Scene ? incoming.HasVideoFrame : incoming.IsPlaying
            || request.PauseAfter && incoming.HasLoadedMedia);

    private void Tick()
    {
        if (_disposed) return;
        if (_loading is { } loading && _incoming is { } incoming)
        {
            if (!IncomingReady(loading, incoming))
            {
                ApplyVolumes();
                if (_clock.Elapsed.TotalSeconds >= 15) SurfaceFailed(incoming, "El nuevo medio no entregó imagen o audio.");
                return;
            }
            if (_desiredPause) incoming.SetPaused(true);
            if (loading.AudioOnly)
            {
                // A hidden decoder becomes audio only after it is ready. The
                // foreground remains untouched throughout loading and crossfade.
                Children.Remove(incoming);
                _audioOutgoing = _background;
                _background = incoming; _backgroundCue = loading.Cue;
                _incoming = null; _loading = null;
                _audioBlend = loading.Options; _audioClock.Restart();
                _audioOutgoing?.BeginCathedralFade(loading.Options);
            }
            else
            {
                _outgoingAudioReplaced = _foregroundAudioReplaced;
                if (!loading.PreserveAudio) _foregroundAudioReplaced = false;
                _outgoing = _current; _outgoingCue = _currentCue;
                _current = incoming; _currentCue = loading.Cue;
                _visible = loading;
                _incoming = null; _loading = null; _blend = loading;
                if (UsesAnimatedLogoExit(loading))
                {
                    Panel.SetZIndex(_outgoing, 100);
                    Panel.SetZIndex(_current, 0);
                    _outgoing.StartAnimatedLogoExit(loading.ExitLogoOptions!);
                }
                if (!KeepOutgoingMedia && !_manualTransition) _outgoing.BeginCathedralFade(loading.Options);
                _clock.Restart();
                if (UsesAnimatedLogoEntrance(loading))
                {
                    _current.Opacity = 1;
                    ApplyVolumes();
                    _current.BeginAnimatedLogoPlayback();
                }
                if (!loading.Blackout && !loading.Hidden && !loading.PauseAfter && loading.Cue?.Kind == CueKind.Bible)
                {
                    if (loading.Style.OpenBibleMode)
                    {
                        var previousSnapshot = _outgoingCue?.Kind == CueKind.Bible ? _outgoing.CaptureOpenBibleSnapshot() : null;
                        _current.BeginOpenBibleAnimation(previousSnapshot, forceFull: previousSnapshot is null);
                    }
                    else if (loading.Style.UsesTextTransition && !UsesAnimatedLogoExit(loading) && (!loading.IsBibleEntry || loading.Options.Kind == "Cut"))
                        _current.BeginBibleTextTransition(loading.SystemTransition);
                }
                if (UsesAnimatedLogoEntrance(loading))
                {
                    _outgoing.SetTransitionCache(true);
                }
                else if (UsesAnimatedLogoExit(loading))
                {
                    _current.SetTransitionCache(true);
                }
                else if (loading.Options.Kind is not ("Cut" or "Move"))
                {
                    _outgoing.SetTransitionCache(true);
                    _current.SetTransitionCache(true);
                }
                _sceneAnimationsPending = true;
                if (loading.Options.Kind == "Move") BeginLiveMove(loading);
                else StartLayerAnimations(loading.Options.Kind != "Cut");
            }
        }
        if (_manualTransition && _manualAutoCompleting && _blend is not null)
        {
            var frac = _manualFinishDurationMs <= 0 ? 1 : Math.Min(1, _clock.Elapsed.TotalMilliseconds / _manualFinishDurationMs);
            _manualProgress = _manualFinishStartProgress + (1 - _manualFinishStartProgress) * frac;
            ManualTransitionProgressChanged?.Invoke(_manualProgress);
        }
        if (_audioBlend is { } audioBlend && _audioClock.Elapsed.TotalMilliseconds >= Math.Max(audioBlend.AudioFadeOutMilliseconds, audioBlend.AudioFadeInMilliseconds)) FinishAudioBlend();
        if (_blend is { } blend && _outgoing is not null)
        {
            if (_sceneAnimationsPending && (_liveMove is null || _liveMove.Started || _liveMove.Failed || _liveMove.Complete))
                StartLayerAnimations(blend.Options.Kind != "Cut");
            var sample = Sample(blend);
            bool animatedEntranceDone = true;
            if (UsesAnimatedLogoEntrance(blend))
            {
                double p = Math.Clamp(_clock.Elapsed.TotalMilliseconds / Math.Max(400.0, blend.LogoOptions.EffectiveEntranceMilliseconds), 0.0, 1.0);
                var (outOpacity, outScale) = AnimatedLogoView.ComputeOutgoingTransform(blend.LogoOptions, p);
                if (outOpacity <= 0.001)
                {
                    if (_outgoing.Visibility != Visibility.Collapsed)
                    {
                        _outgoing.Opacity = 0;
                        _outgoing.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    if (_outgoing.Visibility != Visibility.Visible) _outgoing.Visibility = Visibility.Visible;
                    if (Math.Abs(_outgoing.Opacity - outOpacity) > 0.0005) _outgoing.Opacity = outOpacity;
                    ApplyScale(_outgoing, outScale);
                }
                if (_current.Opacity != 1) _current.Opacity = 1;
                _current.SyncAnimatedLogoEntrance(p);
                animatedEntranceDone = p >= 1.0;
            }
            else if (UsesAnimatedLogoExit(blend))
            {
                var exitOpts = blend.ExitLogoOptions!;
                double p = Math.Clamp(_clock.Elapsed.TotalMilliseconds / Math.Max(400.0, exitOpts.ExitMilliseconds), 0.0, 1.0);
                var (inOpacity, inScale) = AnimatedLogoView.ComputeIncomingTransformOnExit(exitOpts, p);
                if (Math.Abs(_current.Opacity - inOpacity) > 0.0005) _current.Opacity = inOpacity;
                ApplyScale(_current, inScale);
                if (_outgoing.Opacity != 1) _outgoing.Opacity = 1;
                _outgoing.SyncAnimatedLogoExit(p);
                animatedEntranceDone = p >= 1.0;
            }
            else if (_liveMove is { } liveMove)
            {
                _outgoing.Opacity = liveMove.Complete ? 0 : 1;
                // Reveal the live destination in the same tick that hides the
                // outgoing surface; audio fades can continue after the movement.
                if (liveMove.Complete) liveMove.Overlay.Visibility = Visibility.Collapsed;
            }
            else
            {
                _visualEngine.Apply(_outgoing, _current, sample.VisualProgress, ActualWidth, ActualHeight, blend.Options, BackgroundImagePath);
            }
            if (sample.Complete && animatedEntranceDone && (_liveMove is null || _liveMove.Complete)) FinishBlend();
        }
        ApplyVolumes();
        if (_loading is null && _blend is null && _audioBlend is null && _cathedralTails.Count == 0) _timer.Stop();
        else if (_manualTransition && !_manualAutoCompleting && _loading is null && _audioBlend is null && _cathedralTails.Count == 0) _timer.Stop();
    }

    private void StartLayerAnimations(bool animateExit)
    {
        if (animateExit) _outgoing?.BeginSceneExit();
        if (_sceneAnimationsPending && !_current.DisplayedBlackout && !_current.DisplayedHidden) _current.StartSceneAnimations();
        _sceneAnimationsPending = false;
    }

    public void ReplaySceneAnimations() => _current.StartSceneAnimations();
    public void ReplaySceneExit() => _current.BeginSceneExit();
    public void SeekSceneAnimations(double elapsedMilliseconds, bool exit = false) => _current.SeekSceneAnimations(elapsedMilliseconds, exit);

    private CrossfadeSample Sample(Request request)
    {
        if (_manualTransition)
        {
            var p = Math.Clamp(_manualProgress, 0, 1);
            var done = _manualAutoCompleting && p >= 0.999;
            return new CrossfadeSample(p, 1 - p, p, done);
        }
        return CrossfadeTimeline.Sample(_liveMove is { Failed: false } live ? live.Started ? live.ElapsedMilliseconds : 0 : _clock.Elapsed.TotalMilliseconds,
            request.Options.Kind == "Cut" ? 0 : request.Options.DurationMilliseconds,
            !KeepOutgoingMedia && (_outgoing?.HasLoadedMedia == true || _background is not null && (!request.PreserveAudio || ShowsMedia(request)))
                ? request.Options.AudioFadeOutMilliseconds : 0,
            _current.HasLoadedMedia && !_desiredPause && !request.ReusedLiveMedia ? request.Options.AudioFadeInMilliseconds : 0);
    }
    private HashSet<string>? _sharedLayersScratch;
    private void ApplyVolumes()
    {
        if (_disposed) return;
        var transport = _pauseImmediately ? 0 : _transportGain;
        // A source shared by two scenes is one decoder, not two signals to fade.
        // Preserve its gain before updating pool owners so volume never dips mid-transition.
        HashSet<string>? sharedLayers = null;
        _sharedLayersScratch?.Clear();
        if (!_pauseImmediately && (_outgoing?.SceneCanvas ?? _background?.SceneCanvas) is { } from && _current.SceneCanvas is { } to)
        {
            var fromLayers = from.GetLiveLayers();
            var toLayers = to.GetLiveLayers();
            for (var i = 0; i < fromLayers.Count; i++)
            {
                var source = fromLayers[i];
                if (source.Layer.Muted) continue;
                for (var j = 0; j < toLayers.Count; j++)
                {
                    var target = toLayers[j];
                    if (!target.Layer.Muted && target.SourceId == source.SourceId && target.Layer.Volume == source.Layer.Volume)
                    {
                        (_sharedLayersScratch ??= new HashSet<string>(StringComparer.Ordinal)).Add(source.SourceId);
                        sharedLayers = _sharedLayersScratch;
                        break;
                    }
                }
            }
        }
        if (_blend is { } blend && _outgoing is not null)
        {
            var sample = Sample(blend);
            _outgoing.SetMixVolume(_volume, (_outgoingAudioReplaced || _pauseImmediately ? 0 : KeepOutgoingMedia ? 1 : sample.OutgoingGain) * _transportGain, transport, sharedLayers, _transportGain);
            _current.SetMixVolume(_volume, (_foregroundAudioReplaced || _desiredPause ? 0 : blend.ReusedLiveMedia ? 1 : sample.IncomingGain) * _transportGain, transport, sharedLayers, _transportGain);
        }
        else _current.SetMixVolume(_volume, _foregroundAudioReplaced || _pauseImmediately || (_loading is null && _desiredPause) ? 0 : _transportGain, transport, sharedLayers, _transportGain);
        if (_incoming is not null) _incoming.SetMixVolume(_volume, _loading?.ReusedLiveMedia == true ? _transportGain : 0, transport);
        if (_retained is not null) _retained.SetMixVolume(_volume, 0, 0);
        if (_audioOutgoing is not null && _audioBlend is { } fade)
            _audioOutgoing.SetMixVolume(_volume, _pauseImmediately ? 0 :
                _transportGain * CrossfadeTimeline.Sample(_audioClock.Elapsed.TotalMilliseconds, 0, fade.AudioFadeOutMilliseconds, fade.AudioFadeInMilliseconds).OutgoingGain, transport);
        if (_background is not null)
        {
            double gain = 1;
            if (_blend is { } replacement && (ShowsMedia(replacement) || !replacement.PreserveAudio)) gain = Math.Min(gain, Sample(replacement).OutgoingGain);
            if (_audioBlend is { } audio) gain = Math.Min(gain, CrossfadeTimeline.Sample(_audioClock.Elapsed.TotalMilliseconds, 0,
                audio.AudioFadeOutMilliseconds, audio.AudioFadeInMilliseconds).IncomingGain);
            _background.SetMixVolume(_volume, _pauseImmediately ? 0 : gain * _transportGain, transport, sharedLayers, _transportGain);
        }
        UpdateCathedralTails();
    }
    private void FinishAudioBlend()
    {
        if (_audioOutgoing is { } previous) { _audioOutgoing = null; Retire(previous); }
        _audioBlend = null;
    }
    private static void ApplyScale(ProjectionSurface surface, double scale)
    {
        if (scale <= 1.0005)
        {
            if (!ReferenceEquals(surface.RenderTransform, Transform.Identity))
                surface.RenderTransform = Transform.Identity;
            return;
        }
        if (surface.RenderTransform is ScaleTransform st && !st.IsFrozen)
        {
            if (Math.Abs(st.ScaleX - scale) > 0.0002)
            {
                st.ScaleX = scale;
                st.ScaleY = scale;
            }
            return;
        }
        surface.RenderTransformOrigin = new Point(0.5, 0.5);
        surface.RenderTransform = new ScaleTransform(scale, scale);
    }

    private static void ResetVisual(ProjectionSurface surface)
    {
        surface.SetTransitionCache(false);
        surface.Visibility = Visibility.Visible;
        surface.Opacity = 1;
        surface.OpacityMask = null;
        surface.Effect = null;
        surface.Clip = null;
        surface.RenderTransform = Transform.Identity;
        surface.RenderTransformOrigin = new Point();
    }

    private void FinishBlend(bool completeAnimatedLogo = true)
    {
        if (_sceneAnimationsPending) StartLayerAnimations(false);
        EndLiveMove();
        var request = _blend; var outgoing = _outgoing;
        var keepOutgoing = KeepOutgoingMedia;
        var wasManual = _manualTransition;
        _manualTransition = false; _manualAutoCompleting = false; _manualProgress = 0; _manualPreviousVisible = null;
        _visualEngine.Reset(outgoing, _current);
        _blend = null; _outgoing = null; _timer.Stop();
        Panel.SetZIndex(_current, 0);
        ResetVisual(_current);
        if (completeAnimatedLogo) _current.CompleteAnimatedLogoEntrance();
        if (outgoing is not null)
        {
            if (keepOutgoing)
            {
                Children.Remove(outgoing); ResetVisual(outgoing);
                ReleaseBackground();
                _background = outgoing; _backgroundCue = _outgoingCue;
            }
            else if ((request is { Blackout: true } or { Hidden: true }) && SameMedia(_outgoingCue, request.Cue)
                && outgoing.HasLoadedMedia && !outgoing.HasEnded)
            {
                Children.Remove(outgoing); ResetVisual(outgoing);
                ReleaseRetained();
                RememberTail(outgoing.CathedralAudio, owned: false);
                outgoing.Volume = 0; outgoing.SetPaused(true);
                _retained = outgoing; _retainedCue = _outgoingCue;
            }
            else if (!_disposed
                && outgoing.ActiveAnimatedLogoView?.ActiveStyleId is { Length: > 0 } outgoingStyleId
                && outgoingStyleId.StartsWith("web:", StringComparison.OrdinalIgnoreCase)
                && outgoing.HasWarmAnimatedLogoFor(outgoingStyleId))
            {
                RememberTail(outgoing.DetachCathedralTail(), owned: true);
                outgoing.Volume = 0;
                ResetVisual(outgoing);
                outgoing.ParkAnimatedLogo();
                outgoing.IsHitTestVisible = false;
                outgoing.Visibility = Visibility.Hidden;
                outgoing.Opacity = 0;
                Panel.SetZIndex(outgoing, -500);
                ParkWarmLogoSurface(outgoingStyleId, outgoing);
            }
            else
            {
                Children.Remove(outgoing); ResetVisual(outgoing);
                Retire(outgoing);
            }
        }
        if (request is { Blackout: false, Hidden: false }) ReleaseRetained();
        if (request is not null && (ShowsMedia(request) || !request.PreserveAudio)) ReleaseBackground();
        _outgoingCue = null;
        ApplyVolumes();
        if (wasManual) ManualTransitionCompleted?.Invoke(true);
        if (_audioBlend is not null || _cathedralTails.Count > 0) _timer.Start();
        if (_queued is { } queued)
        {
            _queued = null;
            Load(queued);
        }
    }

    private void CancelLoading()
    {
        var loading = _loading;
        _loading = null;
        if (_incoming is { } pending)
        {
            _incoming = null; Children.Remove(pending);
            if (loading?.ReusedLiveMedia == true)
            { _background = pending; _backgroundCue = loading.Cue; }
            else Retire(pending);
        }
        if (_blend is null && _cathedralTails.Count == 0) _timer.Stop();
    }
    private void ReleaseRetained()
    {
        if (_retained is { } retained) { _retained = null; _retainedCue = null; Retire(retained); }
    }
    private void ReleaseBackground()
    {
        if (_background is { } background) { _background = null; _backgroundCue = null; Retire(background); }
    }
    private void Retire(ProjectionSurface surface)
    {
        RememberTail(surface.DetachCathedralTail(), owned: true);
        surface.Volume = 0;
        // Observe native cleanup failures instead of leaving unobserved tasks.
        foreach (var task in _retired.Where(task => task.IsCompleted))
            if (task.Exception is { } error) Debug.WriteLine(error);
        _retired.RemoveAll(task => task.IsCompleted);
        _retired.Add(surface.RetireAsync());
    }
    private void SurfaceFailed(ProjectionSurface surface, string message)
    {
        if (_disposed) return;
        if (ReferenceEquals(surface, _incoming))
        {
            CancelLoading();
            _desiredPause = ActiveSurface.IsPaused; _pauseImmediately = _desiredPause;
            _blackout = DisplayedBlackout; _hidden = DisplayedHidden;
            ApplyVolumes();
            PlaybackError?.Invoke(message + " La salida anterior se conserva.");
        }
        else if (ReferenceEquals(surface, _current) || ReferenceEquals(surface, _background)
            || ReferenceEquals(surface, _outgoing)) PlaybackError?.Invoke(message);
    }

    public void ShowCue(Cue? cue, bool blackout, bool hidden)
    {
        if (_disposed) return;
        CancelTransportFade();
        if (_background is not null)
        {
            var cut = Capture(cue, blackout, hidden, blackout || hidden);
            Enqueue(cut with { Options = cut.Options with { Kind = "Cut", DurationMilliseconds = 0 } });
            return;
        }
        if (_vlc is null && !blackout && !hidden && (cue?.Kind is CueKind.Video or CueKind.Audio
            || cue?.Scene?.Layers.Any(layer => layer.Source.Kind is CueKind.Video or CueKind.Audio) == true))
        { Enqueue(Capture(cue, blackout, hidden, false)); return; }
        _queued = null; CancelLoading();
        if (_manualTransition) CancelManualTransition();
        if (_blend is not null) FinishBlend();
        var request = Capture(cue, blackout, hidden, blackout || hidden);
        var resumeCapture = false;
        _desiredPause = request.PauseAfter; _pauseImmediately = request.PauseAfter;
        _blackout = blackout; _hidden = hidden;
        if ((blackout || hidden) && SameMedia(_currentCue, cue) && _current.HasLoadedMedia)
        {
            ReleaseRetained();
            _retained = _current; _retainedCue = _currentCue;
            _retained.Volume = 0; _retained.SetPaused(true); Children.Remove(_retained);
            _current = CreateSurface(); Children.Add(_current);
        }
        else if (!blackout && !hidden && SameMedia(_retainedCue, cue))
        {
            Children.Remove(_current); Retire(_current);
            _current = _retained!; _retained = null; _retainedCue = null;
            resumeCapture = cue?.Kind is CueKind.WindowCapture or CueKind.BrowserSource;
            _desiredPause = !resumeCapture; Children.Add(_current);
        }
        else if (!blackout && !hidden) ReleaseRetained();
        Configure(_current, request); _appliedOptions = request.Options;
        _visible = request;
        _currentCue = request.Cue; _current.Volume = _desiredPause ? 0 : _volume;
        _current.ShowCue(cue, blackout, hidden);
        if (!blackout && !hidden) _current.StartSceneAnimations();
        if (resumeCapture) _current.SetPaused(false);
    }

    public void SetPaused(bool paused)
    {
        CancelTransportFade();
        SetPausedCore(paused);
    }

    private void SetPausedCore(bool paused)
    {
        if (_disposed) return;
        if (_queued is { } queued) { _queued = queued with { PauseAfter = paused || queued.Blackout || queued.Hidden }; return; }
        _desiredPause = paused || !HasBackgroundMedia && (_blackout || _hidden);
        _pauseImmediately = _desiredPause;
        if (HasBackgroundMedia) ActiveSurface.SetPaused(_desiredPause);
        else if (_loading is null) _current.SetPaused(_desiredPause);
        else if (paused) _current.SetPaused(true);
        _audioOutgoing?.SetPaused(_desiredPause);
        if (_outgoing is not null && _pauseImmediately) _outgoing.SetPaused(true);
        ApplyVolumes();
    }
    public void Restart()
    {
        CancelTransportFade();
        if (_queued is { } queued)
        {
            if (!queued.Blackout && !queued.Hidden) _queued = queued with { PauseAfter = false };
            return;
        }
        if (_disposed || !HasBackgroundMedia && (_blackout || _hidden)) return;
        _desiredPause = _pauseImmediately = false;
        if (_loading is null) ActiveSurface.Restart(); // A loading cue already starts at its beginning.
        ApplyVolumes();
    }
    public void Seek(double position)
    {
        if (_transportPaused == true) SetPausedCore(true);
        CancelTransportFade();
        SeekCore(position);
        ApplyVolumes();
    }

    private void SeekCore(double position)
    {
        if (!_disposed && _queued is null && _loading is null && (HasBackgroundMedia || !_blackout && !_hidden)) ActiveSurface.Seek(position);
    }

    private ProjectionSurface? TryTakeWarmLogoSurface(string? styleId)
    {
        if (string.IsNullOrWhiteSpace(styleId)) return null;
        for (int i = 0; i < _warmLogoSurfaces.Count; i++)
        {
            if (string.Equals(_warmLogoSurfaces[i].StyleId, styleId, StringComparison.OrdinalIgnoreCase))
            {
                var surface = _warmLogoSurfaces[i].Surface;
                _warmLogoSurfaces.RemoveAt(i);
                if (surface.HasWarmAnimatedLogoFor(styleId)) return surface;
                Children.Remove(surface);
                Retire(surface);
                return null;
            }
        }
        return null;
    }

    private void ParkWarmLogoSurface(string styleId, ProjectionSurface surface)
    {
        for (int i = _warmLogoSurfaces.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_warmLogoSurfaces[i].StyleId, styleId, StringComparison.OrdinalIgnoreCase))
            {
                var old = _warmLogoSurfaces[i].Surface;
                _warmLogoSurfaces.RemoveAt(i);
                if (!ReferenceEquals(old, surface))
                {
                    Children.Remove(old);
                    Retire(old);
                }
            }
        }
        _warmLogoSurfaces.Add((styleId, surface));
        while (_warmLogoSurfaces.Count > MaxWarmLogoSurfaces)
        {
            var evicted = _warmLogoSurfaces[0].Surface;
            _warmLogoSurfaces.RemoveAt(0);
            Children.Remove(evicted);
            Retire(evicted);
        }
    }

    private bool HasWarmLogoStyle(string styleId) =>
        _warmLogoSurfaces.Any(item => string.Equals(item.StyleId, styleId, StringComparison.OrdinalIgnoreCase));

    private void ScheduleWarmAnimatedLogo()
    {
        if (_disposed || !_logoOptions.IsAnimated
            || !_logoOptions.AnimatedStyle.StartsWith("web:", StringComparison.OrdinalIgnoreCase))
            return;
        if (HasWarmLogoStyle(_logoOptions.AnimatedStyle))
            return;
        if (!IsLoaded) return;

        _warmLogoTimer ??= CreateWarmLogoTimer();
        _warmLogoTimer.Stop();
        _warmLogoTimer.Start();
    }

    private DispatcherTimer CreateWarmLogoTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(700)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            WarmAnimatedLogoCore();
        };
        return timer;
    }

    private void WarmAnimatedLogoCore()
    {
        if (_disposed || !IsLoaded || !_logoOptions.IsAnimated) return;
        var styleId = _logoOptions.AnimatedStyle;
        if (!styleId.StartsWith("web:", StringComparison.OrdinalIgnoreCase)) return;
        if (HasWarmLogoStyle(styleId)) return;
        if (_current.HasWarmAnimatedLogoFor(styleId) || _loading?.LogoOptions.AnimatedStyle == styleId) return;

        var surface = CreateSurface();
        surface.IsHitTestVisible = false;
        surface.Visibility = Visibility.Hidden;
        surface.Opacity = 0;
        Panel.SetZIndex(surface, -500);
        Children.Insert(0, surface);
        surface.PrewarmAnimatedLogo(_logoOptions);
        ParkWarmLogoSurface(styleId, surface);
    }

    private void ReleaseWarmLogo()
    {
        foreach (var (_, warm) in _warmLogoSurfaces)
        {
            Children.Remove(warm);
            Retire(warm);
        }
        _warmLogoSurfaces.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _warmLogoTimer?.Stop();
        _warmLogoTimer = null;
        CancelTransportFade();
        EndLiveMove(); _liveMoveClient?.Dispose(); _liveMoveClient = null;
        _visualEngine.Dispose();
        _timer.Stop(); _disposed = true;
        StopCathedralTails();
        var surfaces = Surfaces().ToArray(); Children.Clear();
        foreach (var surface in surfaces) _retired.Add(surface.RetireAsync());
        try { Task.WhenAll(_retired).GetAwaiter().GetResult(); }
        catch (Exception error) { Debug.WriteLine(error); }
        finally
        {
            _layerPool.Dispose();
            if (_vlc is not null) { _vlc.Dispose(); _vlc = null; }
            else if (_initialization is { } initialization)
                _ = initialization.ContinueWith(task =>
                {
                    if (task.IsCompletedSuccessfully) task.Result.Dispose();
                    else if (task.Exception is { } error) Debug.WriteLine(error);
                }, TaskScheduler.Default);
        }
        _incoming = _outgoing = _retained = _background = null; _warmLogoSurfaces.Clear(); _loading = _blend = _queued = null;
    }
}
