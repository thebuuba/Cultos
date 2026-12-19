using Culto.Core;
using Xunit;

public class VideoEndBehaviorTests
{
    [Fact]
    public void DisabledAutoLogoFallsBackToBlackoutWhenStandaloneVideoEnds()
    {
        var outcome = VideoEndBehavior.Decide(
            hasEnded: true, isTransitioning: false, isLooping: false,
            isBlackout: false, isTextHidden: false, isLiveVideo: true,
            hasNextInList: false, autoLogoAfterVideo: false, autoLogoVaried: false);

        Assert.Equal(VideoEndOutcome.Blackout, outcome);
    }

    [Fact]
    public void EnabledAutoLogoTransitionsToLogoOrVariedLogoWhenVideoEnds()
    {
        var logoOutcome = VideoEndBehavior.Decide(
            hasEnded: true, isTransitioning: false, isLooping: false,
            isBlackout: false, isTextHidden: false, isLiveVideo: true,
            hasNextInList: false, autoLogoAfterVideo: true, autoLogoVaried: false);

        var variedOutcome = VideoEndBehavior.Decide(
            hasEnded: true, isTransitioning: false, isLooping: false,
            isBlackout: false, isTextHidden: false, isLiveVideo: true,
            hasNextInList: false, autoLogoAfterVideo: true, autoLogoVaried: true);

        Assert.Equal(VideoEndOutcome.Logo, logoOutcome);
        Assert.Equal(VideoEndOutcome.VariedLogo, variedOutcome);
    }

    [Fact]
    public void EnabledAutoTargetSupportsSceneAndTitulosTargets()
    {
        var sceneTarget = VideoEndBehavior.ForScene("image");
        Assert.Equal("scene:image", sceneTarget);
        Assert.Equal("image", VideoEndBehavior.ParseTargetSceneId(sceneTarget));
        Assert.Equal("scene:image", VideoEndBehavior.NormalizeTarget(sceneTarget, legacyVaried: false));
        Assert.Equal(VideoEndBehavior.TargetVariedLogo, VideoEndBehavior.NormalizeTarget(null, legacyVaried: true));
        Assert.Equal(VideoEndBehavior.TargetLogo, VideoEndBehavior.NormalizeTarget(null, legacyVaried: false));

        var outcome = VideoEndBehavior.Decide(
            hasEnded: true, isTransitioning: false, isLooping: false,
            isBlackout: false, isTextHidden: false, isLiveVideo: true,
            hasNextInList: false, autoAfterVideoEnabled: true, autoTarget: sceneTarget);
        Assert.Equal(VideoEndOutcome.Scene, outcome);

        var playlistPriority = VideoEndBehavior.Decide(
            hasEnded: true, isTransitioning: false, isLooping: false,
            isBlackout: false, isTextHidden: false, isLiveVideo: true,
            hasNextInList: true, autoAfterVideoEnabled: true, autoTarget: sceneTarget);
        Assert.Equal(VideoEndOutcome.PlayNext, playlistPriority);
    }

    [Fact]
    public void PlaylistNextVideoTakesPrecedenceOverAutoLogo()
    {
        var outcome = VideoEndBehavior.Decide(
            hasEnded: true, isTransitioning: false, isLooping: false,
            isBlackout: false, isTextHidden: false, isLiveVideo: true,
            hasNextInList: true, autoLogoAfterVideo: true, autoLogoVaried: true);

        Assert.Equal(VideoEndOutcome.PlayNext, outcome);
    }

    [Theory]
    [InlineData(false, false, false, false, false, true)]  // not ended
    [InlineData(true,  true,  false, false, false, true)]  // transitioning
    [InlineData(true,  false, true,  false, false, true)]  // looping
    [InlineData(true,  false, false, true,  false, true)]  // blackout
    [InlineData(true,  false, false, false, true,  true)]  // text hidden (already logo)
    [InlineData(true,  false, false, false, false, false)] // not a live video
    public void GuardsReturnIgnore(bool ended, bool trans, bool loop, bool blackout, bool hidden, bool liveVideo)
    {
        var outcome = VideoEndBehavior.Decide(
            hasEnded: ended, isTransitioning: trans, isLooping: loop,
            isBlackout: blackout, isTextHidden: hidden, isLiveVideo: liveVideo,
            hasNextInList: false, autoLogoAfterVideo: true, autoLogoVaried: false);

        Assert.Equal(VideoEndOutcome.Ignore, outcome);
    }
}
