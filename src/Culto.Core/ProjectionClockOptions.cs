using System.Globalization;
using System.Text.Json.Serialization;

namespace Culto.Core;

public enum ProjectionClockMode { CurrentTime, Countdown }
public enum ClockPosition { TopLeft, TopRight, BottomLeft, BottomRight }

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

    [JsonIgnore]
    public CountdownTimer Timer => _timer ??= new CountdownTimer(DurationSeconds);

    public void Validate()
    {
        if (!Enum.IsDefined(Mode)) throw new ArgumentOutOfRangeException(nameof(Mode));
        if (!Enum.IsDefined(Position)) throw new ArgumentOutOfRangeException(nameof(Position));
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

    public ProjectionClockOptions Copy() => new() {
        Mode = Mode, DurationSeconds = DurationSeconds, ShowSeconds = ShowSeconds,
        Use24Hour = Use24Hour, Overlay = Overlay, Position = Position };
}
