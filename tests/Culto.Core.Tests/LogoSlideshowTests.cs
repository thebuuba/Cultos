using Culto.Core;
using Xunit;

public class LogoSlideshowTests
{
    [Fact]
    public void StartsAtSelectedImageAndHoldsForFullIntervalAfterTransition()
    {
        var slideshow = new LogoSlideshow();
        Assert.Equal("b.png", slideshow.Start(["a.png", "b.png", "c.png"], "b.png", new() { IntervalSeconds = 2 }));
        Assert.Null(slideshow.Advance(0, true));
        Assert.Null(slideshow.Advance(800, true));
        Assert.Null(slideshow.Advance(1000, false));
        Assert.Null(slideshow.Advance(2999, false));
        Assert.Equal("c.png", slideshow.Advance(3000, false));
        Assert.Null(slideshow.Advance(3200, true));
        Assert.Null(slideshow.Advance(3300, false));
        Assert.Equal("a.png", slideshow.Advance(5300, false));
    }

    [Fact]
    public void LateTickAdvancesOnlyOneImageAndStartsANewHold()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png", "c.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(0, false);
        Assert.Equal("b.png", slideshow.Advance(50000, false));
        Assert.Null(slideshow.Advance(50001, false));
        Assert.Null(slideshow.Advance(51000, false));
        Assert.Equal("c.png", slideshow.Advance(51001, false));
    }

    [Fact]
    public void StopAndRestartDiscardThePreviousCountdown()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(0, false);
        slideshow.Stop();
        Assert.False(slideshow.IsRunning);
        Assert.Null(slideshow.CurrentPath);
        Assert.Null(slideshow.Advance(2000, false));
        Assert.Equal("new.png", slideshow.Start(["new.png", "other.png"], null, new() { IntervalSeconds = 2 }));
        Assert.Null(slideshow.Advance(2000, false));
        Assert.Null(slideshow.Advance(3000, false));
        Assert.Equal("other.png", slideshow.Advance(4000, false));
    }

    [Fact]
    public void OlderClockSamplesDoNotOverwriteTheCurrentCountdown()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(1000, false);
        Assert.Null(slideshow.Advance(500, true));
        Assert.Equal("b.png", slideshow.Advance(2000, false));
    }

    [Fact]
    public void ATransitionDuringTheHoldRestartsTheHoldWhenComplete()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(0, false);
        slideshow.Advance(900, true);
        Assert.Null(slideshow.Advance(1100, false));
        Assert.Null(slideshow.Advance(2000, false));
        Assert.Equal("b.png", slideshow.Advance(2100, false));
    }

    [Fact]
    public void ListAndTimingAreSnapshotsAndMissingSelectionUsesFirstImage()
    {
        var paths = new List<string> { "a.png", "", "A.PNG", "b.png" };
        var options = new LogoPlaybackOptions { IntervalSeconds = 1 };
        var slideshow = new LogoSlideshow();
        Assert.Equal("a.png", slideshow.Start(paths, "missing.png", options));
        paths.Clear();
        options.IntervalSeconds = 60;
        slideshow.Advance(0, false);
        Assert.Equal("b.png", slideshow.Advance(1000, false));
        slideshow.Advance(1100, false);
        Assert.Equal("a.png", slideshow.Advance(2100, false));
    }

    [Fact]
    public void EmptyListStopsAndSingleImageNeverTransitionsToItself()
    {
        var slideshow = new LogoSlideshow();
        Assert.Equal("a.png", slideshow.Start(["a.png"], "A.PNG", new()));
        Assert.True(slideshow.IsRunning);
        Assert.Null(slideshow.Advance(0, false));
        Assert.Null(slideshow.Advance(long.MaxValue, false));
        Assert.Null(slideshow.Start([], null, new()));
        Assert.False(slideshow.IsRunning);
        Assert.Null(slideshow.CurrentPath);
    }

    [Theory]
    [InlineData(-10, 0, 1, 100)]
    [InlineData(4000, 5000, 3600, 3000)]
    [InlineData(1.5, 250, 1.5, 250)]
    [InlineData(double.NaN, 300, 10, 300)]
    [InlineData(double.PositiveInfinity, 300, 10, 300)]
    public void OptionsNormalizeWithoutChangingTheSource(double seconds, int transition, double expectedSeconds, int expectedTransition)
    {
        var source = new LogoPlaybackOptions { IntervalSeconds = seconds, TransitionMilliseconds = transition };
        var normalized = source.Normalize();
        Assert.Equal(expectedSeconds, normalized.IntervalSeconds);
        Assert.Equal(expectedTransition, normalized.TransitionMilliseconds);
        Assert.Equal(seconds, source.IntervalSeconds);
        Assert.Equal(transition, source.TransitionMilliseconds);
    }

    [Fact]
    public void AnimatedLogoOptionsNormalizeAndPreserveLegacyJsonCompatibility()
    {
        var raw = new LogoPlaybackOptions
        {
            Mode = "animated",
            AnimatedStyle = "Unknown",
            AnimatedTheme = "InvalidTheme",
            EntranceMilliseconds = 9000,
            ShowChurchText = true,
            ChurchName = "  " + new string('B', 80) + "  ",
            GlowIntensity = 5,
            ImpactStrength = 150,
            CustomSymbolPath = "   "
        };
        var normalized = raw.Normalize();
        Assert.Equal("Animated", normalized.Mode);
        Assert.True(normalized.IsAnimated);
        Assert.Equal("RadiantSlam", normalized.AnimatedStyle);
        Assert.Equal("RoyalGold", normalized.AnimatedTheme);
        Assert.Equal(4000, normalized.EntranceMilliseconds);
        Assert.Equal(60, normalized.ChurchName.Length);
        Assert.Equal(20, normalized.GlowIntensity);
        Assert.Equal(100, normalized.ImpactStrength);
        Assert.Null(normalized.CustomSymbolPath);

        var legacy = System.Text.Json.JsonSerializer.Deserialize<LogoPlaybackOptions>(
            """{"IntervalSeconds":12,"TransitionMilliseconds":400}""")!.Normalize();
        Assert.Equal("Images", legacy.Mode);
        Assert.False(legacy.IsAnimated);
        Assert.False(legacy.IsStopMotion);
        Assert.Equal("Batey Ginebra", legacy.ChurchName);
        Assert.Equal(2700, legacy.EntranceMilliseconds);
        Assert.Equal("RoyalPaper", legacy.StopMotionTheme);
        Assert.Equal("3D", legacy.StopMotionSpinMode);
        Assert.Equal(12, legacy.StopMotionFps);
        Assert.Equal(60, legacy.StopMotionPauseAfterSeconds);
        Assert.True(legacy.UseAnimatedExit);
        Assert.Equal(1150, legacy.ExitMilliseconds);

        var clampedExit = new LogoPlaybackOptions { ExitMilliseconds = 100, UseAnimatedExit = false }.Normalize();
        Assert.False(clampedExit.UseAnimatedExit);
        Assert.Equal(600, clampedExit.ExitMilliseconds);
        var clampedExitHigh = new LogoPlaybackOptions { ExitMilliseconds = 9000 }.Normalize();
        Assert.Equal(2500, clampedExitHigh.ExitMilliseconds);
    }

    [Fact]
    public void StopMotionAnimatedLogoOptionsNormalizeCorrectly()
    {
        var raw = new LogoPlaybackOptions
        {
            Mode = "Animated",
            AnimatedStyle = "StopMotionSpin",
            StopMotionTheme = "CoralPop",
            StopMotionSpinMode = "flat",
            StopMotionFps = 99,
            StopMotionPauseAfterSeconds = 5
        }.Normalize();

        Assert.True(raw.IsAnimated);
        Assert.True(raw.IsStopMotion);
        Assert.Equal("StopMotionSpin", raw.AnimatedStyle);
        Assert.Equal("CoralPop", raw.StopMotionTheme);
        Assert.Equal("Flat", raw.StopMotionSpinMode);
        Assert.Equal(20, raw.StopMotionFps);
        Assert.Equal(15, raw.StopMotionPauseAfterSeconds);

        var disabledPause = (raw with { StopMotionPauseAfterSeconds = 0, StopMotionTheme = "Unknown" }).Normalize();
        Assert.Equal(0, disabledPause.StopMotionPauseAfterSeconds);
        Assert.Equal("RoyalPaper", disabledPause.StopMotionTheme);
    }

    [Fact]
    public void JaPaperCraftAnimatedLogoOptionsNormalizeCorrectly()
    {
        var raw = new LogoPlaybackOptions
        {
            Mode = "Animated",
            AnimatedStyle = "JaPaperCraft",
            JaMotionIntensity = 150
        }.Normalize();

        Assert.True(raw.IsAnimated);
        Assert.True(raw.IsJaPaperCraft);
        Assert.False(raw.IsStopMotion);
        Assert.Equal("JaPaperCraft", raw.AnimatedStyle);
        Assert.Equal(100, raw.JaMotionIntensity);

        var clampedLow = (raw with { JaMotionIntensity = -10 }).Normalize();
        Assert.Equal(0, clampedLow.JaMotionIntensity);
        Assert.Equal(20, new LogoPlaybackOptions().Normalize().JaMotionIntensity);
        Assert.False(new LogoPlaybackOptions().Normalize().JaShowText);

        var variedDefault = LogoPlaybackOptions.CreateDefaultVaried().Normalize();
        Assert.True(variedDefault.IsAnimated);
        Assert.True(variedDefault.IsJaPaperCraft);
        Assert.False(variedDefault.IsSabbathSchoolEditorial);
        Assert.True(variedDefault.IsVariedAnimatedStyle);
        Assert.False(variedDefault.JaShowText);
        Assert.Equal(20, variedDefault.JaMotionIntensity);
    }

    [Fact]
    public void SabbathSchoolEditorialOptionsNormalizeCorrectly()
    {
        var raw = new LogoPlaybackOptions
        {
            Mode = "Animated",
            AnimatedStyle = "SabbathSchoolEditorial",
            SabbathSchoolTheme = "deepnavy",
            SabbathSchoolUse24Hour = true,
            SabbathSchoolShowSeconds = true,
            SabbathSchoolTitle = "  " + new string('A', 100) + "  ",
            SabbathSchoolSubtitle = "  División de Clases  "
        }.Normalize();

        Assert.True(raw.IsAnimated);
        Assert.True(raw.IsSabbathSchoolEditorial);
        Assert.True(raw.IsVariedAnimatedStyle);
        Assert.False(raw.IsJaPaperCraft);
        Assert.Equal("SabbathSchoolEditorial", raw.AnimatedStyle);
        Assert.Equal("DeepNavy", raw.SabbathSchoolTheme);
        Assert.True(raw.SabbathSchoolUse24Hour);
        Assert.True(raw.SabbathSchoolShowSeconds);
        Assert.Equal(80, raw.SabbathSchoolTitle.Length);
        Assert.Equal("División de Clases", raw.SabbathSchoolSubtitle);

        var fallbackTheme = (raw with { SabbathSchoolTheme = "Invalid" }).Normalize();
        Assert.Equal("CreamNavy", fallbackTheme.SabbathSchoolTheme);

        var defaults = new LogoPlaybackOptions().Normalize();
        Assert.Equal("CreamNavy", defaults.SabbathSchoolTheme);
        Assert.False(defaults.SabbathSchoolUse24Hour);
        Assert.False(defaults.SabbathSchoolShowSeconds);
        Assert.Equal("Programa de Escuela Sabática", defaults.SabbathSchoolTitle);
        Assert.Equal("División de Clases", defaults.SabbathSchoolSubtitle);
    }
}
