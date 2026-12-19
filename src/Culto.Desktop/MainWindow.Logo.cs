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
    private bool _liveLogoVaried;
    private string? _liveLogoStartingPath;
    private string[] _liveLogoPaths = [];
    private bool _phraseMorphPlayedOnce;

    internal bool PhraseMorphPlayedOnce => _phraseMorphPlayedOnce;
    internal void ResetPhraseMorphPlayedOnce() => _phraseMorphPlayedOnce = false;

    private bool IsLogoCurrentlyLive => _output is not null && _session.IsTextHidden && !_session.IsBlackout;
    private LogoPlaybackOptions ConfiguredLogoOptions(bool varied) =>
        (varied ? _workspace.VariedLogoPlayback : _workspace.LogoPlayback).Normalize();
    private LogoPlaybackOptions NextConfiguredLogoOptions(bool varied)
    {
        var configured = ConfiguredLogoOptions(varied);
        if (!varied && configured.IsAnimated && CultoPackageManager.Instance.SupportsPhraseOnce(configured.AnimatedStyle))
        {
            bool skip = CultoPackageManager.Instance.ShouldSkipPhrase(configured, _phraseMorphPlayedOnce);
            return configured with { PhraseMorphSkipPhrase = skip };
        }
        return configured;
    }
    private LogoPlaybackOptions ActiveLiveLogoOptions => (_liveLogoOptions ?? ConfiguredLogoOptions(_liveLogoVaried)).Normalize();
    private string? CurrentBackgroundPath => _logoSlides.IsRunning
        ? _logoCurrentPath
        : (_liveLogoVaried ? _workspace.VariedLogoImagePath : _workspace.BackgroundImagePath);

    private bool DoesLiveLogoMatchConfigured(bool varied = false)
    {
        if (!IsLogoCurrentlyLive || _liveLogoVaried != varied) return false;
        var configured = ConfiguredLogoOptions(varied);
        if ((ActiveLiveLogoOptions with { PhraseMorphSkipPhrase = false }) != (configured with { PhraseMorphSkipPhrase = false })) return false;
        if (configured.IsAnimated) return true;
        if (!_logoSlides.IsRunning) return false;
        var available = AvailableLogoPaths(varied).ToArray();
        var initial = InitialLogoPath(varied);
        return string.Equals(_liveLogoStartingPath, initial, StringComparison.OrdinalIgnoreCase)
            && _liveLogoPaths.SequenceEqual(available, StringComparer.OrdinalIgnoreCase);
    }

    private void ClearLiveLogoState()
    {
        _liveLogoOptions = null;
        _liveLogoVaried = false;
        _liveLogoStartingPath = null;
        _liveLogoPaths = [];
    }

    private void LogoRightClick(object sender, MouseButtonEventArgs e)
    {
        if (ChurchBackgroundButton.ContextMenu is { } menu)
        { e.Handled = true; menu.PlacementTarget = ChurchBackgroundButton; menu.IsOpen = true; }
    }

    private void LogoSettingsClick(object sender, RoutedEventArgs e) => OpenLogoSettings(varied: false);

    private void PackageManagerClick(object sender, RoutedEventArgs e)
    {
        var dlg = new PackageManagerDialog(
            onTransitionPresetImported: preset =>
            {
                if (!_workspace.TransitionPresets.Any(p => string.Equals(p.Id, preset.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    _workspace.TransitionPresets.Add(preset);
                    SaveWorkspace();
                    RefreshTransitionPresetChoices();
                }
            },
            onPackageRemoved: packId =>
            {
                var presetId = "pack-" + packId;
                int removed = _workspace.TransitionPresets.RemoveAll(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
                if (removed > 0)
                {
                    if (string.Equals(_workspace.ActiveTransitionPresetId, presetId, StringComparison.OrdinalIgnoreCase))
                        _workspace.ActiveTransitionPresetId = null;
                    _workspace.TransitionRouting = _workspace.TransitionRouting.Normalize(_workspace.TransitionPresets);
                    var validIds = _workspace.TransitionPresets.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
                    foreach (var item in _plan)
                        item.TransitionOverride = TransitionBinding.Normalize(item.TransitionOverride, validIds);
                    _workspace.Plan.Items = _plan.ToList();
                    SaveWorkspace();
                    PlanList.Items.Refresh();
                    RefreshSceneChoices();
                }
            }) { Owner = this };
        dlg.ShowDialog();
        if (dlg.Changed)
        {
            RefreshTransitionPresetChoices();
            UpdateNextTransitionIndicator();
            UpdateSessionLabels();
            SetStatus("Paquetes actualizados.");
        }
    }

    private void OpenLogoSettings(bool varied)
    {
        var currentImages = varied ? _workspace.VariedLogoImages : _workspace.BackgroundImages;
        var currentSelected = varied ? _workspace.VariedLogoImagePath : _workspace.BackgroundImagePath;
        var images = currentImages.Concat(currentSelected is { } path ? [path] : Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var dialog = new LogoSettingsDialog(images, currentSelected, ConfiguredLogoOptions(varied),
            varied ? LogoCatalogMode.Varied : LogoCatalogMode.Adventist,
            phraseAlreadyPlayed: !varied && _phraseMorphPlayedOnce) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var previousImages = varied ? _workspace.VariedLogoImages : _workspace.BackgroundImages;
        var previousPath = varied ? _workspace.VariedLogoImagePath : _workspace.BackgroundImagePath;
        var previousOptions = varied ? _workspace.VariedLogoPlayback : _workspace.LogoPlayback;
        if (varied)
        {
            _workspace.VariedLogoImages = dialog.Images.ToList();
            _workspace.VariedLogoImagePath = dialog.SelectedPath;
            _workspace.VariedLogoPlayback = dialog.Options.Normalize();
        }
        else
        {
            _workspace.BackgroundImages = dialog.Images.ToList();
            _workspace.BackgroundImagePath = dialog.SelectedPath;
            _workspace.LogoPlayback = dialog.Options.Normalize();
        }
        if (!SaveWorkspace())
        {
            if (varied)
            {
                _workspace.VariedLogoImages = previousImages;
                _workspace.VariedLogoImagePath = previousPath;
                _workspace.VariedLogoPlayback = previousOptions;
            }
            else
            {
                _workspace.BackgroundImages = previousImages;
                _workspace.BackgroundImagePath = previousPath;
                _workspace.LogoPlayback = previousOptions;
            }
            return;
        }
        if (!varied)
        {
            var saved = _workspace.LogoPlayback;
            bool styleChanged = !string.Equals(previousOptions.AnimatedStyle, saved.AnimatedStyle, StringComparison.OrdinalIgnoreCase);
            bool textChanged = !string.Equals(previousOptions.PhraseMorphLead, saved.PhraseMorphLead, StringComparison.Ordinal)
                || !string.Equals(previousOptions.PhraseMorphPills, saved.PhraseMorphPills, StringComparison.Ordinal)
                || !string.Equals(previousOptions.GetExtensionSetting("part1"), saved.GetExtensionSetting("part1"), StringComparison.Ordinal)
                || !string.Equals(previousOptions.GetExtensionSetting("part2"), saved.GetExtensionSetting("part2"), StringComparison.Ordinal)
                || !string.Equals(previousOptions.GetExtensionSetting("greeting"), saved.GetExtensionSetting("greeting"), StringComparison.Ordinal)
                || !string.Equals(previousOptions.GetExtensionSetting("playMode"), saved.GetExtensionSetting("playMode"), StringComparison.Ordinal);
            if (dialog.ResetPhraseOnceRequested || styleChanged || textChanged)
            {
                _phraseMorphPlayedOnce = false;
            }
        }
        _logoUnavailable.Clear();
        var previewed = PreviewConfiguredLogo(varied: varied, activatePanel: false);
        UpdateNextTransitionIndicator();
        var label = varied ? "Logos variados" : "Logo";
        SetStatus(previewed && !DoesLiveLogoMatchConfigured(varied)
            ? $"{label} guardado en vista previa. Pulsa Proyectar para enviarlo a pantalla."
            : $"{label} guardado.");
    }

    private bool PreviewConfiguredLogo(SceneTile? scene = null, bool activatePanel = true, bool reportMissing = false, bool? varied = null)
    {
        var isVaried = varied ?? (scene?.Action == "logos-variados");
        var action = isVaried ? "logos-variados" : "logo";
        var logoScene = scene ?? _workspace.SceneTiles.FirstOrDefault(item => item.Action == action)
            ?? new SceneTile { Id = action, Action = action, Label = isVaried ? "Logos variados" : "Logo" };
        if (ConfiguredSceneActive(logoScene) && DoesLiveLogoMatchConfigured(isVaried))
        {
            FollowLivePreview();
            _preparedScene = (logoScene.Id, _session.Prepared?.Id);
            return true;
        }
        var logoOptions = ConfiguredLogoOptions(isVaried);
        if (logoOptions.IsAnimated)
        {
            var cue = new Cue { Kind = CueKind.Scene, Title = isVaried ? "Logos variados" : "Logo animado", Scene = new SceneComposition() };
            PrepareCue(CopyCue(cue));
            _preparedScene = (logoScene.Id, _session.Prepared?.Id);
            _independentScenePreview = true;
            _previewAnimatedLogo = true;
            _previewLogoVaried = isVaried;
            RenderPreparedPreview();
            if (activatePanel) ActivateWorkspacePanel("preview");
            return true;
        }
        var path = InitialLogoPath(isVaried);
        var imageCue = path is not null ? new Cue { Kind = CueKind.Image, Title = isVaried ? "Logos variados" : "Logo", FilePath = path } : null;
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
                    _previewLogoVaried = false;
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
        _previewAnimatedLogo = false;
        _previewLogoVaried = isVaried;
        RenderPreparedPreview();
        if (activatePanel) ActivateWorkspacePanel("preview");
        return true;
    }

    private bool IsPreparedLogoScene => _preparedScene is { } prepared
        && (_session.Prepared?.Id == prepared.CueId || prepared.CueId is null && _session.Prepared is null)
        && (string.Equals(prepared.Id, "logo", StringComparison.Ordinal)
            || string.Equals(prepared.Id, "logos-variados", StringComparison.Ordinal)
            || _workspace.SceneTiles.FirstOrDefault(s => s.Id == prepared.Id)?.Action is "logo" or "logos-variados");

    private IEnumerable<string> AvailableLogoPaths(bool varied = false)
    {
        var images = varied ? _workspace.VariedLogoImages : _workspace.BackgroundImages;
        var selectedPath = varied ? _workspace.VariedLogoImagePath : _workspace.BackgroundImagePath;
        return images
            .Concat(selectedPath is { } selected ? [selected] : Array.Empty<string>())
            .Where(path => !string.IsNullOrWhiteSpace(path) && !_logoUnavailable.Contains(path) && File.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private string? InitialLogoPath(bool varied = false)
    {
        var selectedPath = varied ? _workspace.VariedLogoImagePath : _workspace.BackgroundImagePath;
        return AvailableLogoPaths(varied)
            .FirstOrDefault(path => string.Equals(path, selectedPath, StringComparison.OrdinalIgnoreCase))
            ?? AvailableLogoPaths(varied).FirstOrDefault();
    }

    private bool ShowLogo() => ShowLogoCore(varied: false);

    private bool ShowVariedLogo() => ShowLogoCore(varied: true);

    private bool ShowLogoCore(bool varied, bool skipEntranceAnimation = false)
    {
        _preserveAudioForBackdrop = false;
        return StartLogoPresentation(InitialLogoPath(varied), varied, skipEntranceAnimation);
    }

    private void ShowStartupLogo()
    {
        if (ShowLogoCore(varied: false, skipEntranceAnimation: true)) return;
        // An unavailable logo must never cause a saved hymn to start instead.
        if (EnsureOutput())
        {
            _session.ShowBlackout();
            ApplyBackdropTransition();
        }
        SetStatus("Logo no disponible. Configura una imagen en Logo; el inicio permanece en negro y sin audio.", true);
    }

    private bool StartLogoPresentation(string? preferredPath, bool varied = false, bool skipEntranceAnimation = false)
    {
        var logoOptions = ConfiguredLogoOptions(varied);
        if (logoOptions.IsAnimated)
        {
            if (!skipEntranceAnimation && !varied && CultoPackageManager.Instance.SupportsPhraseOnce(logoOptions.AnimatedStyle))
            {
                bool skipPhrase = CultoPackageManager.Instance.ShouldSkipPhrase(logoOptions, _phraseMorphPlayedOnce);
                logoOptions = logoOptions with { PhraseMorphSkipPhrase = skipPhrase };
                var playMode = logoOptions.GetExtensionSetting("playMode", logoOptions.PhraseMorphPlayOnce ? "once" : "always");
                if (!skipPhrase && string.Equals(playMode, "once", StringComparison.OrdinalIgnoreCase))
                    _phraseMorphPlayedOnce = true;
            }
            StopLogo();
            if (!EnsureOutput()) return false;
            _liveLogoOptions = logoOptions;
            _liveLogoVaried = varied;
            _liveLogoStartingPath = null;
            _liveLogoPaths = [];
            _logoCurrentPath = null;
            _output!.LogoOptions = logoOptions;
            _session.ShowBackground();
            if (skipEntranceAnimation)
            {
                _output.BackgroundImagePath = null;
                _output.ShowCue(null, blackout: false, hideText: true);
                _logoAwaitingOutput = false;
                _isPaused = true;
            }
            else
            {
                _logoAwaitingOutput = true;
                ApplyBackdropTransition();
            }
            UpdateSessionLabels();
            UpdateNextTransitionIndicator();
            SetStatus(skipEntranceAnimation ? "Logo" : (varied ? "Logos variados" : "Logo animado"));
            return true;
        }

        var wasActive = _logoSlides.IsRunning && _session.IsTextHidden && !_session.IsBlackout && _liveLogoVaried == varied;
        var previousPath = _logoCurrentPath;
        var wasAwaitingOutput = _logoAwaitingOutput;
        StopLogo();
        _logoUnavailable.Clear();
        var availablePaths = AvailableLogoPaths(varied).ToArray();
        var path = _logoSlides.Start(availablePaths, preferredPath, logoOptions);
        if (path is null)
        {
            if (wasActive && _output is not null)
            {
                _logoCurrentPath = null;
                _liveLogoOptions = logoOptions;
                _liveLogoVaried = varied;
                _liveLogoStartingPath = null;
                _liveLogoPaths = [];
                _output.BackgroundImagePath = null;
                _output.LogoOptions = logoOptions;
                ApplyBackdropTransition();
            }
            SetStatus(varied ? "Logos variados no tiene imágenes disponibles." : "Logo no tiene imágenes disponibles.", true);
            return false;
        }
        if (!EnsureOutput()) { StopLogo(); return false; }
        if (!TrySelectLogoFrame(path, logoOptions, varied)) { StopLogo(); return false; }
        _liveLogoOptions = logoOptions;
        _liveLogoVaried = varied;
        _liveLogoStartingPath = InitialLogoPath(varied);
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
        if (skipEntranceAnimation)
        {
            _output.BackgroundImagePath = CurrentBackgroundPath;
            _output.ShowCue(null, blackout: false, hideText: true);
            _logoAwaitingOutput = false;
            _isPaused = true;
        }
        else if (!wasActive || !_preserveAudioForBackdrop || !string.Equals(previousPath, _logoCurrentPath, StringComparison.OrdinalIgnoreCase))
        {
            _logoAwaitingOutput = true;
            ApplyBackdropTransition();
        }
        _logoTimer.Start();
        UpdateSessionLabels();
        SetStatus(varied ? "Logos variados" : "Logo");
        return true;
    }

    private bool TrySelectLogoFrame(string path, LogoPlaybackOptions? options = null, bool? varied = null)
    {
        var isVaried = varied ?? _liveLogoVaried;
        var playbackOptions = (options ?? ActiveLiveLogoOptions).Normalize();
        while (true)
        {
            if (CheckMedia(new Cue { Kind = CueKind.Image, Title = isVaried ? "Logos variados" : "Logo", FilePath = path }))
            { _logoCurrentPath = path; return true; }
            _logoUnavailable.Add(path);
            var next = _logoSlides.Start(AvailableLogoPaths(isVaried), null, playbackOptions);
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
