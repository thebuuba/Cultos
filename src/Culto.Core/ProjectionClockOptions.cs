using System.Globalization;
using System.Text.Json.Serialization;

namespace Culto.Core;

public enum ProjectionClockMode { CurrentTime, Countdown }
public enum ClockPosition { TopLeft, TopRight, BottomLeft, BottomRight }
public enum ClockDesign { BroadcastDual, StudioStripe, LiveCapsule }
public enum ClockTransition { BroadcastSlide, StaggerDigits, SmoothFocus, None }
public enum ClockPalette { BroadcastBlue, StudioDark, Teal, RoyalBlue }

public sealed class ProjectionClockOptions
{
    private int _durationSeconds = 300;
    private CountdownTimer? _timer;

    public ProjectionClockMode Mode { get; set; } = ProjectionClockMode.CurrentTime;
    public int DurationSeconds
    {
        get => _durationSeconds;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 86400);
            if (_durationSeconds == value) return;
            _durationSeconds = value;
            _timer?.Reset(value);
        }
    }
    public bool ShowSeconds { get; set; } = true;
    public bool Use24Hour { get; set; } = true;
    public bool Overlay { get; set; }
    public ClockPosition Position { get; set; } = ClockPosition.TopRight;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ClockDesign Design { get; set; } = ClockDesign.BroadcastDual;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ClockTransition Transition { get; set; } = ClockTransition.BroadcastSlide;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ClockPalette Palette { get; set; } = ClockPalette.BroadcastBlue;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HideDate { get; set; }

    [JsonIgnore]
    public bool ShowDate { get => !HideDate; set => HideDate = !value; }

    [JsonIgnore]
    public CountdownTimer Timer => _timer ??= new CountdownTimer(DurationSeconds);

    public void Validate()
    {
        if (!Enum.IsDefined(Mode)) throw new ArgumentOutOfRangeException(nameof(Mode));
        if (!Enum.IsDefined(Position)) throw new ArgumentOutOfRangeException(nameof(Position));
        if (!Enum.IsDefined(Design)) throw new ArgumentOutOfRangeException(nameof(Design));
        if (!Enum.IsDefined(Transition)) throw new ArgumentOutOfRangeException(nameof(Transition));
        if (!Enum.IsDefined(Palette)) throw new ArgumentOutOfRangeException(nameof(Palette));
        ArgumentOutOfRangeException.ThrowIfLessThan(DurationSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(DurationSeconds, 86400);
    }

    public string Format(DateTime now)
    {
        if (Mode == ProjectionClockMode.Countdown)
        {
            var seconds = (int)Math.Ceiling(Timer.Remaining.TotalSeconds);
            return seconds >= 3600
                ? string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}")
                : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60:00}:{seconds % 60:00}");
        }

        var format = Use24Hour ? "HH:mm" : "h:mm";
        if (ShowSeconds) format += ":ss";
        var text = now.ToString(format, CultureInfo.InvariantCulture);
        return Use24Hour ? text : text + (now.Hour < 12 ? " a. m." : " p. m.");
    }

    public ProjectionClockOptions Copy() => new()
    {
        Mode = Mode,
        DurationSeconds = DurationSeconds,
        ShowSeconds = ShowSeconds,
        Use24Hour = Use24Hour,
        Overlay = Overlay,
        Position = Position,
        Design = Design,
        Transition = Transition,
        Palette = Palette,
        HideDate = HideDate
    };
}
