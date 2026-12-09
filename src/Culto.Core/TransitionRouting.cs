using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Culto.Core;

public enum TransitionRuleCategory
{
    System,
    BibleEntry,
    Video,
    Image,
    Audio,
    Text,
    Logo,
    Blackout,
    PowerPoint,
    YouTube,
    Browser,
    CompositeScene
}

public static class TransitionBinding
{
    public const string PresetPrefix = "preset:";
    public const string KindPrefix = "kind:";

    public static string ForPreset(string presetId) => PresetPrefix + presetId.Trim();

    public static string ForKind(string kind) => KindPrefix + kind.Trim();

    public static bool TryGetPresetId(string? binding, out string presetId)
    {
        if (!string.IsNullOrWhiteSpace(binding)
            && binding.StartsWith(PresetPrefix, StringComparison.Ordinal)
            && binding.Length > PresetPrefix.Length)
        {
            presetId = binding[PresetPrefix.Length..].Trim();
            return presetId.Length > 0;
        }
        presetId = "";
        return false;
    }

    public static bool TryGetKind(string? binding, out string kind)
    {
        if (!string.IsNullOrWhiteSpace(binding)
            && binding.StartsWith(KindPrefix, StringComparison.Ordinal)
            && binding.Length > KindPrefix.Length)
        {
            var candidate = binding[KindPrefix.Length..].Trim();
            if (TransitionCatalog.IsValidKind(candidate))
            {
                kind = candidate;
                return true;
            }
        }
        kind = "";
        return false;
    }

    public static string? Normalize(string? binding, IReadOnlyCollection<string>? validPresetIds = null)
    {
        if (string.IsNullOrWhiteSpace(binding)) return null;
        var trimmed = binding.Trim();
        if (TryGetPresetId(trimmed, out var presetId))
            return validPresetIds is null || validPresetIds.Contains(presetId) ? PresetPrefix + presetId : null;
        if (TryGetKind(trimmed, out var kind))
            return KindPrefix + kind;
        if (TransitionCatalog.IsValidKind(trimmed))
            return KindPrefix + trimmed;
        return null;
    }

    public static TransitionOptions? ResolveOptions(
        string? binding,
        TransitionOptions systemDefault,
        IReadOnlyList<TransitionPreset> presets,
        out string label)
    {
        var normalizedDefault = (systemDefault ?? new()).Normalize();
        if (TryGetPresetId(binding, out var presetId))
        {
            var preset = presets.FirstOrDefault(p => p.Id == presetId);
            if (preset is not null)
            {
                label = preset.Name;
                return preset.Options.Normalize();
            }
        }
        else if (TryGetKind(binding, out var kind))
        {
            label = TransitionCatalog.DisplayName(kind);
            return normalizedDefault with { Kind = kind };
        }
        label = "";
        return null;
    }

    public static string Describe(string? binding, IReadOnlyList<TransitionPreset> presets, string inheritLabel = "Predeterminada del sistema")
    {
        if (TryGetPresetId(binding, out var presetId))
        {
            var preset = presets.FirstOrDefault(p => p.Id == presetId);
            if (preset is not null) return preset.Name;
        }
        if (TryGetKind(binding, out var kind))
            return TransitionCatalog.DisplayName(kind);
        return inheritLabel;
    }
}

public sealed record TransitionRouting
{
    public bool Enabled { get; set; } = true;
    public string? BibleEntry { get; set; }
    public string? Video { get; set; }
    public string? Image { get; set; }
    public string? Audio { get; set; }
    public string? Text { get; set; }
    public string? Logo { get; set; }
    public string? Blackout { get; set; }
    public string? PowerPoint { get; set; }
    public string? YouTube { get; set; }
    public string? Browser { get; set; }
    public string? CompositeScene { get; set; }

    public TransitionRouting Normalize(IEnumerable<TransitionPreset>? presets = null)
    {
        HashSet<string>? validIds = presets is null
            ? null
            : presets.Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Id))
                .Select(p => p.Id)
                .ToHashSet(StringComparer.Ordinal);
        return this with
        {
            BibleEntry = TransitionBinding.Normalize(BibleEntry, validIds),
            Video = TransitionBinding.Normalize(Video, validIds),
            Image = TransitionBinding.Normalize(Image, validIds),
            Audio = TransitionBinding.Normalize(Audio, validIds),
            Text = TransitionBinding.Normalize(Text, validIds),
            Logo = TransitionBinding.Normalize(Logo, validIds),
            Blackout = TransitionBinding.Normalize(Blackout, validIds),
            PowerPoint = TransitionBinding.Normalize(PowerPoint, validIds),
            YouTube = TransitionBinding.Normalize(YouTube, validIds),
            Browser = TransitionBinding.Normalize(Browser, validIds),
            CompositeScene = TransitionBinding.Normalize(CompositeScene, validIds)
        };
    }

    public string? GetBinding(TransitionRuleCategory category) => category switch
    {
        TransitionRuleCategory.BibleEntry => BibleEntry,
        TransitionRuleCategory.Video => Video,
        TransitionRuleCategory.Image => Image,
        TransitionRuleCategory.Audio => Audio,
        TransitionRuleCategory.Text => Text,
        TransitionRuleCategory.Logo => Logo,
        TransitionRuleCategory.Blackout => Blackout,
        TransitionRuleCategory.PowerPoint => PowerPoint,
        TransitionRuleCategory.YouTube => YouTube,
        TransitionRuleCategory.Browser => Browser,
        TransitionRuleCategory.CompositeScene => CompositeScene,
        _ => null
    };

    public TransitionRouting WithBinding(TransitionRuleCategory category, string? binding) => category switch
    {
        TransitionRuleCategory.BibleEntry => this with { BibleEntry = binding },
        TransitionRuleCategory.Video => this with { Video = binding },
        TransitionRuleCategory.Image => this with { Image = binding },
        TransitionRuleCategory.Audio => this with { Audio = binding },
        TransitionRuleCategory.Text => this with { Text = binding },
        TransitionRuleCategory.Logo => this with { Logo = binding },
        TransitionRuleCategory.Blackout => this with { Blackout = binding },
        TransitionRuleCategory.PowerPoint => this with { PowerPoint = binding },
        TransitionRuleCategory.YouTube => this with { YouTube = binding },
        TransitionRuleCategory.Browser => this with { Browser = binding },
        TransitionRuleCategory.CompositeScene => this with { CompositeScene = binding },
        _ => this
    };

    public bool HasAnyRule =>
        BibleEntry is not null || Video is not null || Image is not null || Audio is not null
        || Text is not null || Logo is not null || Blackout is not null || PowerPoint is not null
        || YouTube is not null || Browser is not null || CompositeScene is not null;

    public static string CategoryLabel(TransitionRuleCategory category) => category switch
    {
        TransitionRuleCategory.BibleEntry => "Biblia (al entrar)",
        TransitionRuleCategory.Video => "Videos",
        TransitionRuleCategory.Image => "Imágenes",
        TransitionRuleCategory.Audio => "Audio",
        TransitionRuleCategory.Text => "Textos / Himnos",
        TransitionRuleCategory.Logo => "Logo",
        TransitionRuleCategory.Blackout => "Fondo negro",
        TransitionRuleCategory.PowerPoint => "PowerPoint",
        TransitionRuleCategory.YouTube => "YouTube",
        TransitionRuleCategory.Browser => "Navegador",
        TransitionRuleCategory.CompositeScene => "Escenas por capas",
        _ => "Sistema"
    };

    public static TransitionRuleCategory CategoryForCue(Cue? cue, bool blackout = false, bool logo = false)
    {
        if (blackout) return TransitionRuleCategory.Blackout;
        if (logo) return TransitionRuleCategory.Logo;
        if (cue is null) return TransitionRuleCategory.System;
        if (!string.IsNullOrWhiteSpace(cue.YouTubeUrl)) return TransitionRuleCategory.YouTube;
        return cue.Kind switch
        {
            CueKind.Bible => TransitionRuleCategory.BibleEntry,
            CueKind.Video => TransitionRuleCategory.Video,
            CueKind.Image => TransitionRuleCategory.Image,
            CueKind.Audio => TransitionRuleCategory.Audio,
            CueKind.PowerPoint => TransitionRuleCategory.PowerPoint,
            CueKind.WindowCapture => TransitionRuleCategory.YouTube,
            CueKind.BrowserSource => TransitionRuleCategory.Browser,
            CueKind.Scene => TransitionRuleCategory.CompositeScene,
            CueKind.Text => TransitionRuleCategory.Text,
            _ => TransitionRuleCategory.System
        };
    }

    public static TransitionRuleCategory CategoryForSceneAction(string? action, Cue? cue = null) => action switch
    {
        "logo" => TransitionRuleCategory.Logo,
        "logos-variados" => TransitionRuleCategory.Logo,
        "blackout" => TransitionRuleCategory.Blackout,
        "video" => TransitionRuleCategory.Video,
        "image" => TransitionRuleCategory.Image,
        "audio" => TransitionRuleCategory.Audio,
        "powerpoint" => TransitionRuleCategory.PowerPoint,
        "youtube" => TransitionRuleCategory.YouTube,
        "browser" => TransitionRuleCategory.Browser,
        "scene" => TransitionRuleCategory.CompositeScene,
        "program" => TransitionRuleCategory.Text,
        _ => CategoryForCue(cue)
    };
}

public sealed record ResolvedTransition(
    TransitionOptions Options,
    string EffectLabel,
    string SourceLabel,
    bool IsBibleEntry,
    bool IsBibleVerseChange)
{
    public string ShortSummary
    {
        get
        {
            if (Options.Kind == "Cut" && !IsBibleVerseChange) return EffectLabel;
            var secs = (Options.DurationMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
            return $"{EffectLabel} · {secs} s";
        }
    }
}

public static class TransitionResolver
{
    /// <summary>
    /// Optional hook populated by CultoPackageManager so extension/web animated logo packs
    /// supply their own short label without hardcoding private pack names inside Culto.Core.
    /// </summary>
    public static Func<string, string?>? AnimatedLogoLabelResolver { get; set; }

    public static ResolvedTransition Resolve(
        TransitionOptions systemDefault,
        IReadOnlyList<TransitionPreset>? presets,
        TransitionRouting? routing,
        BibleVisualStyle? bibleStyle = null,
        LogoPlaybackOptions? logoOptions = null,
        Cue? cue = null,
        bool blackout = false,
        bool logo = false,
        bool alreadyOnBible = false,
        string? scenePresetId = null,
        string? sceneLabel = null)
    {
        var baseOptions = (systemDefault ?? new()).Normalize();
        var presetList = presets ?? [];
        var effectiveRouting = (routing ?? new()).Normalize(presetList);
        var style = (bibleStyle ?? new()).Normalize();
        var logoPlayback = (logoOptions ?? new()).Normalize();

        // Animated Logo always manages its own entrance transparently over the outgoing scene.
        if (logo && !blackout && logoPlayback.IsAnimated)
        {
            var animOpts = baseOptions with { Kind = "Dissolve", DurationMilliseconds = logoPlayback.EffectiveEntranceMilliseconds };
            var customLabel = AnimatedLogoLabelResolver?.Invoke(logoPlayback.AnimatedStyle);
            var animName = !string.IsNullOrWhiteSpace(customLabel) ? customLabel : "Logo animado";
            return new ResolvedTransition(animOpts, animName, "Logo", IsBibleEntry: false, IsBibleVerseChange: false);
        }

        // Priority 1: explicit SceneTile preset (always respected when launched from that scene tile).
        if (!string.IsNullOrWhiteSpace(scenePresetId))
        {
            var scenePreset = presetList.FirstOrDefault(p => p.Id == scenePresetId);
            if (scenePreset is not null)
            {
                var opts = scenePreset.Options.Normalize();
                var isBibleEntry = !blackout && !logo && cue?.Kind == CueKind.Bible && !alreadyOnBible;
                return new ResolvedTransition(
                    opts,
                    scenePreset.Name,
                    string.IsNullOrWhiteSpace(sceneLabel) ? "Escena" : $"Escena: {sceneLabel}",
                    IsBibleEntry: isBibleEntry,
                    IsBibleVerseChange: false);
            }
        }

        // Global-only mode when operator disables per-scene routing.
        if (!effectiveRouting.Enabled)
        {
            if (!blackout && !logo && cue?.Kind == CueKind.Bible && alreadyOnBible)
                return ResolveBibleVerse(baseOptions, style);
            return new ResolvedTransition(
                baseOptions,
                TransitionCatalog.ShortName(baseOptions.Kind),
                "Sistema (global)",
                IsBibleEntry: false,
                IsBibleVerseChange: false);
        }

        // Priority 2: explicit per-item Order Cue override.
        if (!blackout && !logo && cue is not null && !string.IsNullOrWhiteSpace(cue.TransitionOverride))
        {
            var cueOpts = TransitionBinding.ResolveOptions(cue.TransitionOverride, baseOptions, presetList, out var label);
            if (cueOpts is not null)
            {
                var isBibleEntry = cue.Kind == CueKind.Bible && !alreadyOnBible;
                return new ResolvedTransition(
                    cueOpts,
                    label,
                    "Orden",
                    IsBibleEntry: isBibleEntry,
                    IsBibleVerseChange: false);
            }
        }

        // Bible verse-to-verse stays inside the Bible slide and uses the Bible verse transition.
        if (!blackout && !logo && cue?.Kind == CueKind.Bible && alreadyOnBible)
            return ResolveBibleVerse(baseOptions, style);

        // Priority 3: category rule from TransitionRouting.
        var category = TransitionRouting.CategoryForCue(cue, blackout, logo);
        var categoryBinding = effectiveRouting.GetBinding(category);
        if (!string.IsNullOrWhiteSpace(categoryBinding))
        {
            var catOpts = TransitionBinding.ResolveOptions(categoryBinding, baseOptions, presetList, out var label);
            if (catOpts is not null)
            {
                return new ResolvedTransition(
                    catOpts,
                    label,
                    TransitionRouting.CategoryLabel(category),
                    IsBibleEntry: category == TransitionRuleCategory.BibleEntry,
                    IsBibleVerseChange: false);
            }
        }

        // Entering Bible without an explicit BibleEntry rule inherits the system transition cleanly
        // when per-scene routing is enabled (separating Entry from Verse-to-Verse!).
        if (category == TransitionRuleCategory.BibleEntry)
        {
            return new ResolvedTransition(
                baseOptions,
                TransitionCatalog.ShortName(baseOptions.Kind),
                "Biblia (predeterminada)",
                IsBibleEntry: true,
                IsBibleVerseChange: false);
        }

        // Priority 4: system default transition.
        return new ResolvedTransition(
            baseOptions,
            TransitionCatalog.ShortName(baseOptions.Kind),
            "Sistema",
            IsBibleEntry: false,
            IsBibleVerseChange: false);
    }

    private static ResolvedTransition ResolveBibleVerse(TransitionOptions baseOptions, BibleVisualStyle style)
    {
        if (style.OpenBibleMode)
            return new ResolvedTransition(
                baseOptions with { Kind = "Cut", DurationMilliseconds = 0 },
                "Biblia abierta",
                "Biblia · Entre versículos",
                IsBibleEntry: false,
                IsBibleVerseChange: true);

        if (style.UsesTextTransition)
        {
            var name = BibleTextTransitionCatalog.TryGet(style.Transition, out var preset)
                ? preset.Name
                : (style.Transition == "Cut" ? "Corte" : style.Transition == "Dissolve" ? "Disolver" : "Del sistema");
            return new ResolvedTransition(
                baseOptions with { Kind = "Cut", DurationMilliseconds = style.TransitionMilliseconds },
                name,
                "Biblia · Entre versículos",
                IsBibleEntry: false,
                IsBibleVerseChange: true);
        }

        if (style.Transition is "Cut" or "Dissolve")
        {
            return new ResolvedTransition(
                baseOptions with { Kind = style.Transition, DurationMilliseconds = style.TransitionMilliseconds },
                style.Transition == "Cut" ? "Corte" : "Disolver",
                "Biblia · Entre versículos",
                IsBibleEntry: false,
                IsBibleVerseChange: true);
        }

        return new ResolvedTransition(
            baseOptions,
            TransitionCatalog.ShortName(baseOptions.Kind),
            "Biblia · Entre versículos",
            IsBibleEntry: false,
            IsBibleVerseChange: true);
    }
}
