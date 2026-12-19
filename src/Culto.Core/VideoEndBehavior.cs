namespace Culto.Core;

public enum VideoEndOutcome
{
    Ignore,
    PlayNext,
    Blackout,
    Logo,
    VariedLogo,
    Scene
}

public static class VideoEndBehavior
{
    public const string TargetLogo = "logo";
    public const string TargetVariedLogo = "logos-variados";
    public const string SceneTargetPrefix = "scene:";

    public static string ForScene(string sceneId) => SceneTargetPrefix + (sceneId ?? "").Trim();

    public static string? ParseTargetSceneId(string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || !target.StartsWith(SceneTargetPrefix, StringComparison.OrdinalIgnoreCase))
            return null;
        var id = target[SceneTargetPrefix.Length..].Trim();
        return id.Length > 0 ? id : null;
    }

    public static string NormalizeTarget(string? target, bool legacyVaried)
    {
        if (string.IsNullOrWhiteSpace(target))
            return legacyVaried ? TargetVariedLogo : TargetLogo;
        var trimmed = target.Trim();
        if (string.Equals(trimmed, TargetLogo, StringComparison.OrdinalIgnoreCase)) return TargetLogo;
        if (string.Equals(trimmed, TargetVariedLogo, StringComparison.OrdinalIgnoreCase)) return TargetVariedLogo;
        if (ParseTargetSceneId(trimmed) is { } sceneId) return ForScene(sceneId);
        return legacyVaried ? TargetVariedLogo : TargetLogo;
    }

    public static VideoEndOutcome Decide(
        bool hasEnded,
        bool isTransitioning,
        bool isLooping,
        bool isBlackout,
        bool isTextHidden,
        bool isLiveVideo,
        bool hasNextInList,
        bool autoLogoAfterVideo,
        bool autoLogoVaried) =>
        Decide(
            hasEnded,
            isTransitioning,
            isLooping,
            isBlackout,
            isTextHidden,
            isLiveVideo,
            hasNextInList,
            autoLogoAfterVideo,
            autoLogoVaried ? TargetVariedLogo : TargetLogo);

    public static VideoEndOutcome Decide(
        bool hasEnded,
        bool isTransitioning,
        bool isLooping,
        bool isBlackout,
        bool isTextHidden,
        bool isLiveVideo,
        bool hasNextInList,
        bool autoAfterVideoEnabled,
        string? autoTarget)
    {
        if (!hasEnded || isTransitioning || isLooping || isBlackout || isTextHidden || !isLiveVideo)
            return VideoEndOutcome.Ignore;
        if (hasNextInList)
            return VideoEndOutcome.PlayNext;
        if (autoAfterVideoEnabled)
        {
            if (ParseTargetSceneId(autoTarget) is not null)
                return VideoEndOutcome.Scene;
            if (string.Equals(autoTarget?.Trim(), TargetVariedLogo, StringComparison.OrdinalIgnoreCase))
                return VideoEndOutcome.VariedLogo;
            return VideoEndOutcome.Logo;
        }
        return VideoEndOutcome.Blackout;
    }
}
