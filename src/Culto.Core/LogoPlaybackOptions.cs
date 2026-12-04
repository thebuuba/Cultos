using System.Text.Json.Serialization;

namespace Culto.Core;

public sealed record LogoPlaybackOptions
{
    public double IntervalSeconds { get; set; } = 10;
    public int TransitionMilliseconds { get; set; } = 300;
    public string Mode { get; set; } = "Images";
    public string AnimatedStyle { get; set; } = "RadiantSlam";
    public string AnimatedTheme { get; set; } = "RoyalGold";
    public string StopMotionTheme { get; set; } = "RoyalPaper";
    public string StopMotionSpinMode { get; set; } = "3D";
    public int StopMotionFps { get; set; } = 12;
    public int StopMotionPauseAfterSeconds { get; set; } = 60;
    public int JaMotionIntensity { get; set; } = 20;
    public bool JaShowText { get; set; } = false;
    public int EntranceMilliseconds { get; set; } = 2700;

    public static LogoPlaybackOptions CreateDefaultVaried() => new()
    {
        Mode = "Animated",
        AnimatedStyle = "JaPaperCraft",
        JaShowText = false,
        JaMotionIntensity = 20,
        EntranceMilliseconds = 2050,
        UseAnimatedExit = true,
        ExitMilliseconds = 1150
    };
    public bool UseAnimatedExit { get; set; } = true;
    public int ExitMilliseconds { get; set; } = 1150;
    public bool ShowChurchText { get; set; } = true;
    public string ChurchName { get; set; } = "Batey Ginebra";
    public int GlowIntensity { get; set; } = 65;
    public int ImpactStrength { get; set; } = 75;
    public string? CustomSymbolPath { get; set; }

    [JsonIgnore]
    public bool IsAnimated => string.Equals(Mode, "Animated", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsStopMotion => string.Equals(AnimatedStyle, "StopMotionSpin", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsJaPaperCraft => string.Equals(AnimatedStyle, "JaPaperCraft", StringComparison.OrdinalIgnoreCase);

    public LogoPlaybackOptions Normalize()
    {
        var cleanName = (ChurchName ?? "").Trim();
        if (cleanName.Length > 60) cleanName = cleanName[..60];
        int normalizedPause = StopMotionPauseAfterSeconds <= 0
            ? 0
            : Math.Clamp(StopMotionPauseAfterSeconds, 15, 300);
        return this with
        {
            IntervalSeconds = double.IsFinite(IntervalSeconds) ? Math.Clamp(IntervalSeconds, 1, 3600) : 10,
            TransitionMilliseconds = Math.Clamp(TransitionMilliseconds, 100, 3000),
            Mode = string.Equals(Mode, "Animated", StringComparison.OrdinalIgnoreCase) ? "Animated" : "Images",
            AnimatedStyle = AnimatedStyle is "RadiantSlam" or "StopMotionSpin" or "JaPaperCraft" ? AnimatedStyle : "RadiantSlam",
            AnimatedTheme = AnimatedTheme is "RoyalGold" or "CelestialBlue" or "AmberSanctuary" ? AnimatedTheme : "RoyalGold",
            StopMotionTheme = StopMotionTheme is "RoyalPaper" or "EarthOlive" or "CoralPop" ? StopMotionTheme : "RoyalPaper",
            StopMotionSpinMode = string.Equals(StopMotionSpinMode, "Flat", StringComparison.OrdinalIgnoreCase) ? "Flat" : "3D",
            StopMotionFps = Math.Clamp(StopMotionFps, 8, 20),
            StopMotionPauseAfterSeconds = normalizedPause,
            JaMotionIntensity = Math.Clamp(JaMotionIntensity, 0, 100),
            EntranceMilliseconds = Math.Clamp(EntranceMilliseconds, 1600, 4000),
            ExitMilliseconds = Math.Clamp(ExitMilliseconds, 600, 2500),
            ChurchName = cleanName,
            GlowIntensity = Math.Clamp(GlowIntensity, 20, 100),
            ImpactStrength = Math.Clamp(ImpactStrength, 0, 100),
            CustomSymbolPath = string.IsNullOrWhiteSpace(CustomSymbolPath) ? null : CustomSymbolPath.Trim()
        };
    }
}
