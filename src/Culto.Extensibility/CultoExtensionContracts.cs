using System;
using System.Collections.Generic;
using System.Windows;
using Culto.Core;

namespace Culto.Extensibility;

public enum LogoCatalogGroup
{
    Primary,
    Varied
}

public sealed record AnimatedLogoStyleDescriptor(
    string Id,
    string DisplayName,
    string TransitionLabel,
    LogoCatalogGroup Catalog = LogoCatalogGroup.Primary,
    bool SupportsChurchText = true,
    bool SupportsCustomSymbol = true,
    bool SupportsGlowAndImpact = false,
    int DefaultEntranceMilliseconds = 2400,
    int DefaultExitMilliseconds = 1150,
    string? SourcePackId = null,
    bool IsWebPack = false,
    string? Description = null);

public interface IAnimatedLogoRenderer : IDisposable
{
    FrameworkElement Visual { get; }
    bool IsAnimating { get; }
    bool IsExiting { get; }
    bool IsAutoPaused { get; }

    void Configure(LogoPlaybackOptions options);
    void StartEntrance(LogoPlaybackOptions options, bool externalProgressSync = false);
    void ShowSettled(LogoPlaybackOptions options);
    void SyncEntranceProgress(double progress);
    void CompleteEntranceToLive();
    void StartExit(LogoPlaybackOptions? options = null, bool externalProgressSync = false);
    void SyncExitProgress(double progress);
    void SeekForCapture(LogoPlaybackOptions options, double progress, double liveTimeSeconds);
    void SeekExitForCapture(LogoPlaybackOptions options, double exitProgress, double liveTimeSeconds = 4.2);
    void Stop();

    (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransform(LogoPlaybackOptions options, double progress);
    (double IncomingOpacity, double IncomingScale) ComputeIncomingTransformOnExit(LogoPlaybackOptions options, double exitProgress);
    int? GetEffectiveEntranceMilliseconds(LogoPlaybackOptions options) => null;
}

public interface IAnimatedLogoExtension
{
    IReadOnlyList<AnimatedLogoStyleDescriptor> Styles { get; }
    bool HandlesStyle(string styleId);
    IAnimatedLogoRenderer CreateRenderer(string styleId);

    /// <summary>
    /// Optional style-specific editor panel embedded inside CultoPro's Logo dialog.
    /// Call updateOption(updater, refreshLiveOnly) whenever an option changes.
    /// </summary>
    UIElement? CreateOptionsEditor(
        string styleId,
        LogoPlaybackOptions current,
        Action<Func<LogoPlaybackOptions, LogoPlaybackOptions>, bool> updateOption,
        Action? onRequestReplay = null);

    (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransform(LogoPlaybackOptions options, double progress);
    (double IncomingOpacity, double IncomingScale) ComputeIncomingTransformOnExit(LogoPlaybackOptions options, double exitProgress);
    int? GetEffectiveEntranceMilliseconds(LogoPlaybackOptions options) => null;
}

public interface ICultoExtensionPack
{
    string PackId { get; }
    string DisplayName { get; }
    string Version { get; }
    string Author { get; }
    IAnimatedLogoExtension? AnimatedLogos { get; }
}
