using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private readonly LogoSlideshow _logoSlides = new();
    private readonly Stopwatch _logoClock = new();
    private readonly DispatcherTimer _logoTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly HashSet<string> _logoUnavailable = new(StringComparer.OrdinalIgnoreCase);
    private bool _logoTimerInitialized, _logoAwaitingOutput;
    private string? _logoCurrentPath;
    private LogoPlaybackOptions? _liveLogoOptions;
    private string? _liveLogoStartingPath;
    private string[] _liveLogoPaths = [];

    private bool IsLogoCurrentlyLive => _output is not null && _session.IsTextHidden && !_session.IsBlackout;
    private LogoPlaybackOptions ActiveLiveLogoOptions => (_liveLogoOptions ?? _workspace.LogoPlayback).Normalize();
    private string? CurrentBackgroundPath => _logoSlides.IsRunning ? _logoCurrentPath : _workspace.BackgroundImagePath;

    private bool DoesLiveLogoMatchConfigured()
    {
        if (!IsLogoCurrentlyLive) return false;
        var configured = _workspace.LogoPlayback.Normalize();
        if (ActiveLiveLogoOptions != configured) return false;
        if (configured.IsAnimated) return true;
        if (!_logoSlides.IsRunning) return false;
        var available = AvailableLogoPaths().ToArray();
        var initial = InitialLogoPath();
        return string.Equals(_liveLogoStartingPath, initial, StringComparison.OrdinalIgnoreCase)
            && _liveLogoPaths.SequenceEqual(available, StringComparer.OrdinalIgnoreCase);
    }

    private void ClearLiveLogoState()
    {
        _liveLogoOptions = null;
        _liveLogoStartingPath = null;
        _liveLogoPaths = [];
    }

    private void LogoRightClick(object sender, MouseButtonEventArgs e)
    {
        if (ChurchBackgroundButton.ContextMenu is { } menu)
        { e.Handled = true; menu.PlacementTarget = ChurchBackgroundButton; menu.IsOpen = true; }
    }

    private void LogoSettingsClick(object sender, RoutedEventArgs e)
    {
        var images = _workspace.BackgroundImages.Concat(_workspace.BackgroundImagePath is { } path ? [path] : Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var dialog = new LogoSettingsDialog(images, _workspace.BackgroundImagePath, _workspace.LogoPlayback) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var previousImages = _workspace.BackgroundImages;
        var previousPath = _workspace.BackgroundImagePath;
        var previousOptions = _workspace.LogoPlayback;
        _workspace.BackgroundImages = dialog.Images.ToList();
        _workspace.BackgroundImagePath = dialog.SelectedPath;
        _workspace.LogoPlayback = dialog.Options.Normalize();
        if (!SaveWorkspace())
        {
            _workspace.BackgroundImages = previousImages;
            _workspace.BackgroundImagePath = previousPath;
            _workspace.LogoPlayback = previousOptions;
            return;
        }
        _logoUnavailable.Clear();
        var previewed = PreviewConfiguredLogo(activatePanel: false);
        UpdateNextTransitionIndicator();
        SetStatus(previewed && !DoesLiveLogoMatchConfigured()
            ? "Logo guardado en vista previa. Pulsa Proyectar para enviarlo a pantalla."
            : "Logo guardado.");
    }

    private bool PreviewConfiguredLogo(SceneTile? scene = null, bool activatePanel = true, bool reportMissing = false)
    {
        var logoScene = scene ?? _workspace.SceneTiles.FirstOrDefault(item => item.Action == "logo")
            ?? new SceneTile { Id = "logo", Action = "logo", Label = "Logo" };
        if (ConfiguredSceneActive(logoScene) && DoesLiveLogoMatchConfigured())
        {
            FollowLivePreview();
            _preparedScene = (logoScene.Id, _session.Prepared?.Id);
            return true;
        }
        var logoOptions = _workspace.LogoPlayback.Normalize();
        if (logoOptions.IsAnimated)
        {
            var cue = new Cue { Kind = CueKind.Scene, Title = "Logo animado", Scene = new SceneComposition() };
            PrepareCue(CopyCue(cue));
            _preparedScene = (logoScene.Id, _session.Prepared?.Id);
            _independentScenePreview = true;
            _previewAnimatedLogo = true;
            RenderPreparedPreview();
            if (activatePanel) ActivateWorkspacePanel("preview");
            return true;
        }
        var path = InitialLogoPath();
        var imageCue = path is not null ? new Cue { Kind = CueKind.Image, Title = "Logo", FilePath = path } : null;
        if (imageCue is null)
        {
            if (IsPreparedLogoScene)
            {
                if (_output is not null) FollowLivePreview();
                else
                {
                    _preparedScene = null;
                    _independentScenePreview = false;
                    _previewAnimatedLogo = false;
                    RenderPreparedPreview();
                }
            }
            if (reportMissing) SetStatus("Configura primero el contenido de esta escena.");
            return false;
        }
        if (!CheckMedia(imageCue)) return false;
        PrepareCue(CopyCue(imageCue));
        _preparedScene = (logoScene.Id, _session.Prepared?.Id);
        _independentScenePreview = true;
        RenderPreparedPreview();
        if (activatePanel) ActivateWorkspacePanel("preview");
        return true;
    }

    private bool IsPreparedLogoScene => _preparedScene is { } prepared
        && (_session.Prepared?.Id == prepared.CueId || prepared.CueId is null && _session.Prepared is null)
        && (string.Equals(prepared.Id, "logo", StringComparison.Ordinal)
            || _workspace.SceneTiles.FirstOrDefault(s => s.Id == prepared.Id)?.Action == "logo");

    private IEnumerable<string> AvailableLogoPaths() => _workspace.BackgroundImages
        .Concat(_workspace.BackgroundImagePath is { } selected ? [selected] : Array.Empty<string>())
        .Where(path => !string.IsNullOrWhiteSpace(path) && !_logoUnavailable.Contains(path) && File.Exists(path))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    private string? InitialLogoPath() => AvailableLogoPaths()
        .FirstOrDefault(path => string.Equals(path, _workspace.BackgroundImagePath, StringComparison.OrdinalIgnoreCase))
        ?? AvailableLogoPaths().FirstOrDefault();

    private bool ShowLogo()
    {
        _preserveAudioForBackdrop = false;
        return StartLogoPresentation(InitialLogoPath());
    }

    private void ShowStartupLogo()
    {
        if (ShowLogo()) return;
        // An unavailable logo must never cause a saved hymn to start instead.
        if (EnsureOutput())
        {
            _session.ShowBlackout();
            ApplyBackdropTransition();
        }
        SetStatus("Logo no disponible. Configura una imagen en Logo; el inicio permanece en negro y sin audio.", true);
    }

    private bool StartLogoPresentation(string? preferredPath)
    {
        var logoOptions = _workspace.LogoPlayback.Normalize();
        if (logoOptions.IsAnimated)
        {
            StopLogo();
            if (!EnsureOutput()) return false;
            _liveLogoOptions = logoOptions;
            _liveLogoStartingPath = null;
            _liveLogoPaths = [];
            _logoCurrentPath = null;
            _output!.LogoOptions = logoOptions;
            _session.ShowBackground();
            _logoAwaitingOutput = true;
            ApplyBackdropTransition();
            UpdateSessionLabels();
            SetStatus("Logo animado");
            return true;
        }

        var wasActive = _logoSlides.IsRunning && _session.IsTextHidden && !_session.IsBlackout;
        var previousPath = _logoCurrentPath;
        var wasAwaitingOutput = _logoAwaitingOutput;
        StopLogo();
        _logoUnavailable.Clear();
        var availablePaths = AvailableLogoPaths().ToArray();
        var path = _logoSlides.Start(availablePaths, preferredPath, logoOptions);
        if (path is null)
        {
            if (wasActive && _output is not null)
            {
                _logoCurrentPath = null;
                _liveLogoOptions = logoOptions;
                _liveLogoStartingPath = null;
                _liveLogoPaths = [];
                _output.BackgroundImagePath = null;
                _output.LogoOptions = logoOptions;
                ApplyBackdropTransition();
            }
            SetStatus("Logo no tiene imágenes disponibles.", true);
            return false;
        }
        if (!EnsureOutput()) { StopLogo(); return false; }
        if (!TrySelectLogoFrame(path, logoOptions)) { StopLogo(); return false; }
        _liveLogoOptions = logoOptions;
        _liveLogoStartingPath = InitialLogoPath();
        _liveLogoPaths = availablePaths;
        _output!.LogoOptions = logoOptions;
        if (!_logoTimerInitialized)
        {
            _logoTimerInitialized = true;
            _logoTimer.Tick += (_, _) => AdvanceLogo();
        }
        _session.ShowBackground();
        _logoClock.Restart();
        _logoAwaitingOutput = wasAwaitingOutput;
        if (!wasActive || !_preserveAudioForBackdrop || !string.Equals(previousPath, _logoCurrentPath, StringComparison.OrdinalIgnoreCase))
        {
            _logoAwaitingOutput = true;
            ApplyBackdropTransition();
        }
        _logoTimer.Start();
        UpdateSessionLabels();
        SetStatus("Logo");
        return true;
    }

    private bool TrySelectLogoFrame(string path, LogoPlaybackOptions? options = null)
    {
        var playbackOptions = (options ?? ActiveLiveLogoOptions).Normalize();
        while (true)
        {
            if (CheckMedia(new Cue { Kind = CueKind.Image, Title = "Logo", FilePath = path }))
            { _logoCurrentPath = path; return true; }
            _logoUnavailable.Add(path);
            var next = _logoSlides.Start(AvailableLogoPaths(), null, playbackOptions);
            if (next is null) return false;
            path = next;
        }
    }

    private void AdvanceLogo()
    {
        if (_closing || _output is null || !_session.IsTextHidden || _session.IsBlackout)
        { StopLogo(); return; }
        if (!_logoSlides.IsRunning || _logoAwaitingOutput || _pendingCuePlayback.IsPending) return;
        var next = _logoSlides.Advance(_logoClock.ElapsedMilliseconds, _output.IsTransitioning);
        if (next is null) return;
        if (!TrySelectLogoFrame(next)) { StopLogo(); SetStatus("Logo no tiene imágenes disponibles.", true); return; }
        _logoAwaitingOutput = true;
        ApplyBackdropTransition(logoSlideCycle: true);
    }

    private void StopLogo()
    {
        _logoTimer.Stop(); _logoClock.Stop(); _logoSlides.Stop();
        _logoAwaitingOutput = false;
    }

    private void SyncLogoPlayback()
    {
        if (_logoSlides.IsRunning && (_output is null || !_session.IsTextHidden || _session.IsBlackout)) StopLogo();
    }

    private void RestoreLogoContentClick(object sender, RoutedEventArgs e)
    {
        if (_output is null) return;
        StopLogo(); _session.RestoreContent(); ApplyBackdropTransition();
    }
}
