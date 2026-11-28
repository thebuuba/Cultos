using System.Globalization;
using System.Text.Json;
using Culto.Core;
using Xunit;

namespace Culto.Core.Tests;

public sealed class ProjectionClockTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(86401)]
    public void InvalidDurationsAreRejectedWithoutChangingTimer(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CountdownTimer(seconds));
        var timer = new CountdownTimer(60);
        Assert.Throws<ArgumentOutOfRangeException>(() => timer.Reset(seconds));
        Assert.Equal(TimeSpan.FromSeconds(60), timer.Remaining);
        var options = new ProjectionClockOptions();
        Assert.Throws<ArgumentOutOfRangeException>(() => options.DurationSeconds = seconds);
        Assert.Equal(300, options.DurationSeconds);
    }

    [Fact]
    public void PauseAndResumePreserveFractionalElapsedTime()
    {
        var time = new ManualTimeProvider();
        var timer = new CountdownTimer(10, time);
        Assert.False(timer.IsRunning);
        timer.Start();
        time.AdvanceMilliseconds(1250);
        timer.Start(); // Repeated start must not lose elapsed time.
        timer.Pause();
        Assert.False(timer.IsRunning);
        Assert.Equal(TimeSpan.FromMilliseconds(8750), timer.Remaining);
        time.AdvanceMilliseconds(5000);
        Assert.Equal(TimeSpan.FromMilliseconds(8750), timer.Remaining);
        timer.Start();
        time.AdvanceMilliseconds(750);
        Assert.Equal(TimeSpan.FromSeconds(8), timer.Remaining);
    }

    [Fact]
    public void IrregularReadsAndCivilClockChangesDoNotChangeElapsedTime()
    {
        var time = new ManualTimeProvider();
        var timer = new CountdownTimer(60, time);
        timer.Start();
        time.AdvanceMilliseconds(123);
        Assert.Equal(TimeSpan.FromMilliseconds(59877), timer.Remaining);
        time.UtcNow = time.UtcNow.AddDays(-5);
        time.AdvanceMilliseconds(9876);
        Assert.Equal(TimeSpan.FromMilliseconds(50001), timer.Remaining);
        time.UtcNow = time.UtcNow.AddYears(1);
        time.AdvanceMilliseconds(1);
        Assert.Equal(TimeSpan.FromSeconds(50), timer.Remaining);
    }

    [Fact]
    public void ExpirationClampsToZeroAndOnlyResetRestartsIt()
    {
        var time = new ManualTimeProvider();
        var timer = new CountdownTimer(1, time);
        timer.Start();
        time.AdvanceMilliseconds(1000);
        Assert.False(timer.IsRunning); // Expiration is observed without reading Remaining first.
        Assert.Equal(TimeSpan.Zero, timer.Remaining);
        timer.Start();
        Assert.False(timer.IsRunning);
        time.AdvanceMilliseconds(10000);
        timer.Pause();
        Assert.Equal(TimeSpan.Zero, timer.Remaining);
        timer.Reset(86400);
        Assert.False(timer.IsRunning);
        Assert.Equal(TimeSpan.FromDays(1), timer.Remaining);
        timer.Start();
        time.AdvanceMilliseconds(1500);
        timer.Reset(30);
        Assert.False(timer.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(30), timer.Remaining);
    }

    [Theory]
    [InlineData(true, true, 0, "00:04:05")]
    [InlineData(true, false, 13, "13:04")]
    [InlineData(false, true, 0, "12:04:05 a. m.")]
    [InlineData(false, false, 12, "12:04 p. m.")]
    [InlineData(false, true, 23, "11:04:05 p. m.")]
    public void CurrentTimeFormattingIsDeterministic(bool use24Hour, bool seconds, int hour, string expected)
    {
        var options = new ProjectionClockOptions { Use24Hour = use24Hour, ShowSeconds = seconds };
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal(expected, options.Format(new DateTime(2026, 11, 21, hour, 4, 5)));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData(1, "00:01")]
    [InlineData(300, "05:00")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "01:00:00")]
    [InlineData(86400, "24:00:00")]
    public void CountdownFormattingAlwaysIncludesSeconds(int seconds, string expected)
    {
        var options = new ProjectionClockOptions {
            Mode = ProjectionClockMode.Countdown, DurationSeconds = seconds, ShowSeconds = false };
        Assert.Equal(expected, options.Format(DateTime.MinValue));
    }

    [Fact]
    public void ValidationRejectsUnknownModesAndPositions()
    {
        var options = new ProjectionClockOptions();
        options.Validate();
        options.Mode = (ProjectionClockMode)99;
        Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
        options.Mode = ProjectionClockMode.Countdown;
        options.Position = (ClockPosition)99;
        Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
    }

    [Fact]
    public void ChangingDurationResetsExistingTimerButAssigningSameDurationKeepsRunning()
    {
        var options = new ProjectionClockOptions { DurationSeconds = 10 };
        var timer = options.Timer;
        timer.Start();
        options.DurationSeconds = 10;
        Assert.True(timer.IsRunning);
        options.DurationSeconds = 20;
        Assert.Same(timer, options.Timer);
        Assert.False(timer.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(20), timer.Remaining);
    }

    [Fact]
    public void PersistenceIncludesConfigurationButNoRuntimeAndLoadsStoppedTimer()
    {
        var cue = new Cue { Clock = ConfiguredClock() };
        cue.Clock.Timer.Start();
        var json = JsonSerializer.Serialize(cue);
        using var document = JsonDocument.Parse(json);
        var clock = document.RootElement.GetProperty("Clock");
        Assert.Equal(6, clock.EnumerateObject().Count());
        Assert.False(clock.TryGetProperty("Timer", out _));
        var loaded = JsonSerializer.Deserialize<Cue>(json)!;
        AssertConfiguration(loaded.Clock!);
        Assert.False(loaded.Clock!.Timer.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(75), loaded.Clock.Timer.Remaining);
        Assert.NotSame(cue.Clock.Timer, loaded.Clock.Timer);
        Assert.Null(JsonSerializer.Deserialize<Cue>("{}")!.Clock);
    }

    [Fact]
    public void CueCopiesShareLiveClockWhileNewOrderDuplicatesAreIndependent()
    {
        var cue = new Cue { Clock = ConfiguredClock() };
        cue.Clock.Timer.Start();
        var preview = cue.Copy();
        Assert.Same(cue.Clock, preview.Clock);
        preview.Clock!.Timer.Pause();
        Assert.False(cue.Clock.Timer.IsRunning);
        cue.Clock.Timer.Start();
        var duplicate = cue.Copy(true);
        Assert.NotEqual(cue.Id, duplicate.Id);
        Assert.NotSame(cue.Clock, duplicate.Clock);
        Assert.NotSame(cue.Clock.Timer, duplicate.Clock!.Timer);
        AssertConfiguration(duplicate.Clock);
        Assert.False(duplicate.Clock.Timer.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(75), duplicate.Clock.Timer.Remaining);
        duplicate.Clock.DurationSeconds = 20;
        Assert.Equal(75, cue.Clock.DurationSeconds);
    }

    [Fact]
    public void PreviewFollowsOnlyTheSameClockRuntime()
    {
        var cue = new Cue { Clock = ConfiguredClock() };
        var session = new PresentationSession();
        session.Prepare(cue);
        session.GoLive();
        Assert.True(session.PreviewFollowsLive);
        session.Prepare(cue.Copy());
        Assert.True(session.PreviewFollowsLive);
        var edited = cue.Copy();
        edited.Clock = cue.Clock.Copy();
        session.Prepare(edited);
        Assert.False(session.PreviewFollowsLive);
        session.FollowLive();
        Assert.True(session.PreviewFollowsLive);
        Assert.Same(session.Live!.Clock, session.Prepared!.Clock);
    }

    [Fact]
    public void BroadcastDesignTransitionPaletteAndDateSurvivePersistenceAndValidation()
    {
        var clock = new ProjectionClockOptions
        {
            Design = ClockDesign.StudioStripe,
            Transition = ClockTransition.StaggerDigits,
            Palette = ClockPalette.Teal,
            ShowDate = false
        };
        clock.Validate();
        var copy = clock.Copy();
        Assert.Equal(ClockDesign.StudioStripe, copy.Design);
        Assert.Equal(ClockTransition.StaggerDigits, copy.Transition);
        Assert.Equal(ClockPalette.Teal, copy.Palette);
        Assert.False(copy.ShowDate);

        var json = JsonSerializer.Serialize(new Cue { Clock = clock });
        var loaded = JsonSerializer.Deserialize<Cue>(json)!.Clock!;
        Assert.Equal(ClockDesign.StudioStripe, loaded.Design);
        Assert.Equal(ClockTransition.StaggerDigits, loaded.Transition);
        Assert.Equal(ClockPalette.Teal, loaded.Palette);
        Assert.False(loaded.ShowDate);

        loaded.Design = (ClockDesign)99;
        Assert.Throws<ArgumentOutOfRangeException>(() => loaded.Validate());
        loaded.Design = ClockDesign.LiveCapsule;
        loaded.Transition = (ClockTransition)99;
        Assert.Throws<ArgumentOutOfRangeException>(() => loaded.Validate());
        loaded.Transition = ClockTransition.SmoothFocus;
        loaded.Palette = (ClockPalette)99;
        Assert.Throws<ArgumentOutOfRangeException>(() => loaded.Validate());
    }

    private static ProjectionClockOptions ConfiguredClock() => new() {
        Mode = ProjectionClockMode.Countdown, DurationSeconds = 75, ShowSeconds = false,
        Use24Hour = false, Overlay = true, Position = ClockPosition.BottomLeft };

    private static void AssertConfiguration(ProjectionClockOptions clock)
    {
        Assert.Equal(ProjectionClockMode.Countdown, clock.Mode);
        Assert.Equal(75, clock.DurationSeconds);
        Assert.False(clock.ShowSeconds);
        Assert.False(clock.Use24Hour);
        Assert.True(clock.Overlay);
        Assert.Equal(ClockPosition.BottomLeft, clock.Position);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UnixEpoch;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _timestamp;
        public override DateTimeOffset GetUtcNow() => UtcNow;
        public void AdvanceMilliseconds(int milliseconds) => _timestamp += milliseconds;
    }
}
