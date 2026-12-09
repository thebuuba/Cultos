using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Culto.Core;

public sealed record LogoPlaybackOptions
{
    public const string BuiltInCleanFadeStyle = "CleanFade";
    public const string WebStylePrefix = "web:";

    public double IntervalSeconds { get; set; } = 10;
    public int TransitionMilliseconds { get; set; } = 300;
    public string Mode { get; set; } = "Images";
    public string AnimatedStyle { get; set; } = BuiltInCleanFadeStyle;
    public string AnimatedTheme { get; set; } = "Midnight";
    public string SilkBevelTheme { get; set; } = "SilkRoyal";
    public string TrimPathsTheme { get; set; } = "Obsidian";
    public string TrimPathsLayout { get; set; } = "Vertical";
    public string StopMotionTheme { get; set; } = "RoyalPaper";
    public string StopMotionSpinMode { get; set; } = "3D";
    public int StopMotionFps { get; set; } = 12;
    public int StopMotionPauseAfterSeconds { get; set; } = 60;
    public int JaMotionIntensity { get; set; } = 20;
    public bool JaShowText { get; set; } = false;
    public string JaKineticTheme { get; set; } = "Electric";
    public string JaKineticLayout { get; set; } = "Vertical";
    public bool JaKineticShowText { get; set; } = true;
    public string SabbathSchoolTheme { get; set; } = "CreamNavy";
    public bool SabbathSchoolUse24Hour { get; set; } = false;
    public bool SabbathSchoolShowSeconds { get; set; } = false;
    public string SabbathSchoolTitle { get; set; } = "Programa";
    public string SabbathSchoolSubtitle { get; set; } = "";
    public string PhraseMorphTheme { get; set; } = "SageIvory";
    public string PhraseMorphLead { get; set; } = "";
    public string PhraseMorphPills { get; set; } = "";
    public bool PhraseMorphPlayOnce { get; set; } = true;
    [JsonIgnore]
    public bool PhraseMorphSkipPhrase { get; set; } = false;
    public int EntranceMilliseconds { get; set; } = 2200;

    /// <summary>Optional hook populated by CultoPackageManager so extension styles can override entrance timing.</summary>
    public static Func<LogoPlaybackOptions, int>? EffectiveEntranceResolver { get; set; }

    [JsonIgnore]
    public int EffectiveEntranceMilliseconds =>
        EffectiveEntranceResolver?.Invoke(this) is int resolved && resolved >= 400
            ? resolved
            : EntranceMilliseconds;

    /// <summary>Generic key-value settings for user/web/extension packs (e.g. "theme", custom fields).</summary>
    public Dictionary<string, string>? ExtensionSettings { get; set; }

    public static LogoPlaybackOptions CreateDefaultVaried() => new()
    {
        Mode = "Images",
        AnimatedStyle = BuiltInCleanFadeStyle,
        EntranceMilliseconds = 2050,
        UseAnimatedExit = true,
        ExitMilliseconds = 1150
    };

    public bool UseAnimatedExit { get; set; } = true;
    public int ExitMilliseconds { get; set; } = 1150;
    public bool ShowChurchText { get; set; } = true;
    public string ChurchName { get; set; } = "";
    public int GlowIntensity { get; set; } = 65;
    public int ImpactStrength { get; set; } = 75;
    public string? CustomSymbolPath { get; set; }

    [JsonIgnore]
    public bool IsAnimated => string.Equals(Mode, "Animated", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsCleanFade => string.Equals(AnimatedStyle, BuiltInCleanFadeStyle, StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsWebStyle => AnimatedStyle?.StartsWith(WebStylePrefix, StringComparison.OrdinalIgnoreCase) == true;

    public string GetExtensionSetting(string key, string fallback = "") =>
        ExtensionSettings is not null && ExtensionSettings.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val)
            ? val
            : fallback;

    public LogoPlaybackOptions WithExtensionSetting(string key, string value)
    {
        var copy = ExtensionSettings is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(ExtensionSettings, StringComparer.OrdinalIgnoreCase);
        copy[key] = value;
        return this with { ExtensionSettings = copy };
    }

    public LogoPlaybackOptions Normalize()
    {
        var cleanName = (ChurchName ?? "").Trim();
        if (cleanName.Length > 60) cleanName = cleanName[..60];
        var cleanSsTitle = (SabbathSchoolTitle ?? "").Trim();
        if (cleanSsTitle.Length > 80) cleanSsTitle = cleanSsTitle[..80];
        var cleanSsSubtitle = (SabbathSchoolSubtitle ?? "").Trim();
        if (cleanSsSubtitle.Length > 80) cleanSsSubtitle = cleanSsSubtitle[..80];
        var cleanStyle = string.IsNullOrWhiteSpace(AnimatedStyle) ? BuiltInCleanFadeStyle : AnimatedStyle.Trim();
        if (cleanStyle.Length > 80) cleanStyle = cleanStyle[..80];
        var cleanTheme = string.IsNullOrWhiteSpace(AnimatedTheme) ? "Midnight" : AnimatedTheme.Trim();
        int normalizedPause = StopMotionPauseAfterSeconds <= 0
            ? 0
            : Math.Clamp(StopMotionPauseAfterSeconds, 15, 300);
        return this with
        {
            IntervalSeconds = double.IsFinite(IntervalSeconds) ? Math.Clamp(IntervalSeconds, 1, 3600) : 10,
            TransitionMilliseconds = Math.Clamp(TransitionMilliseconds, 100, 3000),
            Mode = string.Equals(Mode, "Animated", StringComparison.OrdinalIgnoreCase) ? "Animated" : "Images",
            AnimatedStyle = cleanStyle,
            AnimatedTheme = cleanTheme,
            SilkBevelTheme = string.IsNullOrWhiteSpace(SilkBevelTheme) ? "SilkRoyal" : SilkBevelTheme.Trim(),
            TrimPathsTheme = string.IsNullOrWhiteSpace(TrimPathsTheme) ? "Obsidian" : TrimPathsTheme.Trim(),
            TrimPathsLayout = string.Equals(TrimPathsLayout, "Horizontal", StringComparison.OrdinalIgnoreCase) ? "Horizontal" : "Vertical",
            StopMotionTheme = string.IsNullOrWhiteSpace(StopMotionTheme) ? "RoyalPaper" : StopMotionTheme.Trim(),
            StopMotionSpinMode = string.Equals(StopMotionSpinMode, "Flat", StringComparison.OrdinalIgnoreCase) ? "Flat" : "3D",
            StopMotionFps = Math.Clamp(StopMotionFps, 8, 20),
            StopMotionPauseAfterSeconds = normalizedPause,
            JaMotionIntensity = Math.Clamp(JaMotionIntensity, 0, 100),
            JaKineticTheme = string.IsNullOrWhiteSpace(JaKineticTheme) ? "Electric" : JaKineticTheme.Trim(),
            JaKineticLayout = string.Equals(JaKineticLayout, "Horizontal", StringComparison.OrdinalIgnoreCase) ? "Horizontal" : "Vertical",
            SabbathSchoolTheme = string.Equals(SabbathSchoolTheme, "DeepNavy", StringComparison.OrdinalIgnoreCase) ? "DeepNavy" : "CreamNavy",
            SabbathSchoolTitle = cleanSsTitle,
            SabbathSchoolSubtitle = cleanSsSubtitle,
            PhraseMorphTheme = string.IsNullOrWhiteSpace(PhraseMorphTheme) ? "SageIvory" : PhraseMorphTheme.Trim(),
            PhraseMorphLead = (PhraseMorphLead ?? "").Trim(),
            PhraseMorphPills = (PhraseMorphPills ?? "").Trim(),
            EntranceMilliseconds = Math.Clamp(EntranceMilliseconds, 800, 5000),
            ExitMilliseconds = Math.Clamp(ExitMilliseconds, 400, 3000),
            ChurchName = cleanName,
            GlowIntensity = Math.Clamp(GlowIntensity, 20, 100),
            ImpactStrength = Math.Clamp(ImpactStrength, 0, 100),
            CustomSymbolPath = string.IsNullOrWhiteSpace(CustomSymbolPath) ? null : CustomSymbolPath.Trim()
        };
    }
}
