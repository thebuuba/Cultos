using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Culto.Core;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public sealed class CueTransitionDisplayConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var binding = values.Length > 0 ? values[0] as string : null;
        if (string.IsNullOrWhiteSpace(binding)) return "";
        var presets = values.Length > 1 ? values[1] as IReadOnlyList<TransitionPreset> : null;
        var label = TransitionBinding.Describe(binding, presets ?? [], "");
        return string.IsNullOrWhiteSpace(label) ? "" : "Transición: " + label;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public partial class MainWindow
{
    private TransitionOptions? _sceneTransitionOverride;
    private string? _sceneTransitionOverridePresetId;
    private string? _sceneTransitionOverrideLabel;
    private bool _updatingRoutingToggle;

    public IReadOnlyList<TransitionPreset> TransitionPresetsForDisplay => _workspace.TransitionPresets;

    private TransitionOptions CurrentTransitions => (_sceneTransitionOverride ?? _workspace.Transitions).Normalize();

    private bool IsLiveOnBible => _output is not null && !_output.DisplayedBlackout && !_output.DisplayedHidden
        && _output.DisplayedCue?.Kind == CueKind.Bible;

    private void WithSceneTransition(SceneTile scene, Action action)
    {
        var previousOptions = _sceneTransitionOverride;
        var previousPresetId = _sceneTransitionOverridePresetId;
        var previousLabel = _sceneTransitionOverrideLabel;
        var preset = _workspace.TransitionPresets.FirstOrDefault(p => p.Id == scene.TransitionPresetId);
        if (preset is not null)
        {
            _sceneTransitionOverride = preset.Options.Normalize();
            _sceneTransitionOverridePresetId = preset.Id;
            _sceneTransitionOverrideLabel = scene.AccessibleName;
        }
        try { action(); }
        finally
        {
            _sceneTransitionOverride = previousOptions;
            _sceneTransitionOverridePresetId = previousPresetId;
            _sceneTransitionOverrideLabel = previousLabel;
        }
    }

    private ResolvedTransition ResolveTransitionFor(
        Cue? cue,
        bool blackout = false,
        bool logo = false,
        string? explicitScenePresetId = null,
        string? explicitSceneLabel = null,
        LogoPlaybackOptions? logoOptionsOverride = null)
    {
        return TransitionResolver.Resolve(
            _workspace.Transitions,
            _workspace.TransitionPresets,
            _workspace.TransitionRouting,
            _workspace.BibleStyle,
            logoOptionsOverride ?? _workspace.LogoPlayback,
            cue: cue,
            blackout: blackout,
            logo: logo,
            alreadyOnBible: IsLiveOnBible,
            scenePresetId: explicitScenePresetId ?? _sceneTransitionOverridePresetId,
            sceneLabel: explicitSceneLabel ?? _sceneTransitionOverrideLabel);
    }

    private ResolvedTransition ResolvePreparedTransitionForCue(Cue? cue)
    {
        string? scenePresetId = null;
        string? sceneLabel = null;
        bool blackout = false;
        bool logo = false;

        if (_preparedScene is { } prepared
            && _workspace.SceneTiles.FirstOrDefault(s => s.Id == prepared.Id) is { } tile
            && (prepared.CueId is null || cue?.Id == prepared.CueId))
        {
            scenePresetId = tile.TransitionPresetId;
            sceneLabel = tile.AccessibleName;
            blackout = tile.Action == "blackout";
            logo = tile.Action == "logo";
        }

        return ResolveTransitionFor(cue, blackout: blackout, logo: logo, explicitScenePresetId: scenePresetId, explicitSceneLabel: sceneLabel);
    }

    private void UpdateNextTransitionIndicator()
    {
        if (!_ready) return;
        if (RoutingModeToggle is not null)
        {
            _updatingRoutingToggle = true;
            try
            {
                var enabled = _workspace.TransitionRouting.Enabled;
                RoutingModeToggle.IsChecked = enabled;
                RoutingModeToggle.ToolTip = enabled
                    ? "Automático por escena activo (clic para forzar una sola transición global)"
                    : "Modo global único activo (clic para activar transiciones por escena)";
            }
            finally { _updatingRoutingToggle = false; }
        }
        if (NextTransitionSummary is null || NextTransitionSource is null) return;

        var cue = _session.Prepared;
        if (cue is null && _preparedScene is null)
        {
            var sys = _workspace.Transitions.Normalize();
            var secs = (sys.DurationMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
            NextTransitionSummary.Text = sys.Kind == "Cut" ? "Corte" : $"{TransitionCatalog.ShortName(sys.Kind)} · {secs} s";
            NextTransitionSource.Text = _workspace.TransitionRouting.Enabled ? "Mapa por escena" : "Global";
            return;
        }

        var resolved = ResolvePreparedTransitionForCue(cue);
        NextTransitionSummary.Text = resolved.ShortSummary;
        NextTransitionSource.Text = resolved.SourceLabel;
    }

    private void RoutingModeToggleClick(object sender, RoutedEventArgs e)
    {
        if (!_ready || _updatingRoutingToggle || RoutingModeToggle is null) return;
        var previous = _workspace.TransitionRouting;
        var enabled = RoutingModeToggle.IsChecked == true;
        _workspace.TransitionRouting = (_workspace.TransitionRouting ?? new()) with { Enabled = enabled };
        if (!SaveWorkspace())
        {
            _workspace.TransitionRouting = previous;
            UpdateNextTransitionIndicator();
            return;
        }
        UpdateNextTransitionIndicator();
        SetStatus(enabled
            ? "Transiciones por escena activadas (automático)."
            : "Modo global activado: todas las pantallas usarán la transición seleccionada.");
    }

    private string? _transitionPresetSignature;
    private void RefreshTransitionPresetChoices()
    {
        var signature = System.Text.Json.JsonSerializer.Serialize(_workspace.TransitionPresets.Select(p => new { p.Id, p.Name }));
        if (signature == _transitionPresetSignature) return;
        _transitionPresetSignature = signature;
        foreach (var item in SceneTransitionPicker.Items.OfType<ComboBoxItem>().Where(i => (i.Tag as string)?.StartsWith("preset:") == true).ToArray())
            SceneTransitionPicker.Items.Remove(item);
        foreach (var preset in _workspace.TransitionPresets)
            SceneTransitionPicker.Items.Add(new ComboBoxItem { Tag = "preset:" + preset.Id, Content = preset.Name });
    }

    private void TransitionSettingsClick(object sender, RoutedEventArgs e) => OpenTransitionCenter(startOnRouting: false);

    private void OpenTransitionMapClick(object sender, RoutedEventArgs e) => OpenTransitionCenter(startOnRouting: true);

    private void OpenTransitionCenter(bool startOnRouting)
    {
        var context = new TransitionCenterContext(
            _workspace.TransitionRouting,
            _workspace.BibleStyle,
            _workspace.LogoPlayback,
            _workspace.SceneTiles,
            StartOnRouting: startOnRouting);

        var dialog = new TransitionDialog(
            _workspace.Transitions,
            _workspace.TransitionPresets,
            _workspace.ActiveTransitionPresetId,
            _workspace.BackgroundImagePath,
            context) { Owner = this };

        if (dialog.ShowDialog() != true) return;

        var liveLogoMatchedBefore = DoesLiveLogoMatchConfigured();
        var previous = _workspace.Transitions;
        var previousPresets = _workspace.TransitionPresets;
        var previousActive = _workspace.ActiveTransitionPresetId;
        var previousRouting = _workspace.TransitionRouting;
        var previousBible = _workspace.BibleStyle;
        var previousLogo = _workspace.LogoPlayback;
        var previousScenes = _workspace.SceneTiles;

        _workspace.Transitions = dialog.Options;
        _workspace.TransitionPresets = dialog.Presets.ToList();
        _workspace.ActiveTransitionPresetId = dialog.ActivePresetId;
        _workspace.TransitionRouting = dialog.Routing;
        if (dialog.UpdatedBibleStyle is { } updatedBible) _workspace.BibleStyle = updatedBible;
        if (dialog.UpdatedLogoPlayback is { } updatedLogo) _workspace.LogoPlayback = updatedLogo;
        if (dialog.UpdatedSceneTiles is { } updatedScenes) _workspace.SceneTiles = updatedScenes.ToList();

        var validPresetIds = _workspace.TransitionPresets.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in _plan)
            item.TransitionOverride = TransitionBinding.Normalize(item.TransitionOverride, validPresetIds);
        _workspace.Plan.Items = _plan.ToList();

        if (!SaveWorkspace())
        {
            _workspace.Transitions = previous;
            _workspace.TransitionPresets = previousPresets;
            _workspace.ActiveTransitionPresetId = previousActive;
            _workspace.TransitionRouting = previousRouting;
            _workspace.BibleStyle = previousBible;
            _workspace.LogoPlayback = previousLogo;
            _workspace.SceneTiles = previousScenes;
            return;
        }

        _sceneTileSignature = null;
        if (_output is not null)
        {
            _output.Transitions = _workspace.Transitions;
            _output.BibleStyle = _workspace.BibleStyle.Normalize();
            if (!IsLogoCurrentlyLive || liveLogoMatchedBefore)
            {
                if (liveLogoMatchedBefore) _liveLogoOptions = _workspace.LogoPlayback.Normalize();
                _output.LogoOptions = ActiveLiveLogoOptions;
            }
        }
        _preview.BibleStyle = _workspace.BibleStyle.Normalize();
        SyncOpenBibleToggle();
        RefreshSceneChoices();
        PlanList.Items.Refresh();
        UpdateNextTransitionIndicator();
        SetStatus("Transiciones guardadas.");

        if (dialog.RequestedOpenBibleStyle)
            BibleStyleClick(this, new RoutedEventArgs());
        else if (dialog.RequestedOpenLogoSettings)
            LogoSettingsClick(this, new RoutedEventArgs());
    }

    private void PopulateCueTransitionMenuItems(ItemCollection items, Cue cue)
    {
        var category = TransitionRouting.CategoryForCue(cue);
        var catBinding = _workspace.TransitionRouting.GetBinding(category);
        var autoDetail = _workspace.TransitionRouting.Enabled
            ? (catBinding is not null
                ? TransitionBinding.Describe(catBinding, _workspace.TransitionPresets)
                : TransitionCatalog.ShortName(_workspace.Transitions.Kind))
            : TransitionCatalog.ShortName(_workspace.Transitions.Kind);

        var currentOverride = TransitionBinding.Normalize(
            cue.TransitionOverride,
            _workspace.TransitionPresets.Select(p => p.Id).ToHashSet(StringComparer.Ordinal));

        var autoItem = new MenuItem
        {
            Header = $"Automático · {TransitionRouting.CategoryLabel(category)} ({autoDetail})",
            IsCheckable = true,
            IsChecked = currentOverride is null
        };
        autoItem.Click += (_, _) => SetOrderCueTransitionOverride(cue, null);
        items.Add(autoItem);

        if (_workspace.TransitionPresets.Count > 0)
        {
            items.Add(new Separator());
            foreach (var preset in _workspace.TransitionPresets)
            {
                var binding = TransitionBinding.ForPreset(preset.Id);
                var secs = (preset.Options.DurationMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
                var presetItem = new MenuItem
                {
                    Header = preset.Options.Kind == "Cut"
                        ? $"{preset.Name} (Corte)"
                        : $"{preset.Name} ({TransitionCatalog.ShortName(preset.Options.Kind)} · {secs} s)",
                    IsCheckable = true,
                    IsChecked = currentOverride == binding
                };
                presetItem.Click += (_, _) => SetOrderCueTransitionOverride(cue, binding);
                items.Add(presetItem);
            }
        }

        items.Add(new Separator());
        foreach (var info in TransitionCatalog.Effects)
        {
            var binding = TransitionBinding.ForKind(info.Kind);
            var effectItem = new MenuItem
            {
                Header = info.Name,
                IsCheckable = true,
                IsChecked = currentOverride == binding
            };
            effectItem.Click += (_, _) => SetOrderCueTransitionOverride(cue, binding);
            items.Add(effectItem);
        }

        items.Add(new Separator());
        var openCenter = new MenuItem { Header = "Organizar transiciones por escena…" };
        openCenter.Click += (_, _) => OpenTransitionCenter(startOnRouting: true);
        items.Add(openCenter);
    }

    private void SetOrderCueTransitionOverride(Cue cue, string? binding)
    {
        if (!_plan.Contains(cue)) return;
        var previous = cue.TransitionOverride;
        cue.TransitionOverride = binding;
        _workspace.Plan.Items = _plan.ToList();
        if (!SaveWorkspace())
        {
            cue.TransitionOverride = previous;
            return;
        }
        // Keep prepared copy synced if this exact cue is currently prepared in Preview
        if (_session.Prepared?.Id == cue.Id)
            _session.Prepared.TransitionOverride = binding;
        PlanList.Items.Refresh();
        UpdateNextTransitionIndicator();
        var desc = string.IsNullOrWhiteSpace(binding)
            ? $"Transición automática restaurada para «{cue.Title}»."
            : $"Transición de «{cue.Title}»: {TransitionBinding.Describe(binding, _workspace.TransitionPresets)}.";
        SetStatus(desc);
    }
}
