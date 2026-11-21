namespace Culto.Core;

public sealed class CountdownTimer
{
    private readonly TimeProvider _timeProvider;
    private TimeSpan _remaining;
    private long _startedAt;
    private bool _isRunning;

    public CountdownTimer(int seconds, TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        Reset(seconds);
    }

    public TimeSpan Remaining
    {
        get
        {
            if (!_isRunning) return _remaining;
            var remaining = _remaining - _timeProvider.GetElapsedTime(_startedAt);
            if (remaining > TimeSpan.Zero) return remaining;
            _remaining = TimeSpan.Zero;
            _isRunning = false;
            return TimeSpan.Zero;
        }
    }

    public bool IsRunning
    {
        get { _ = Remaining; return _isRunning; }
    }

    public void Start()
    {
        if (IsRunning || _remaining <= TimeSpan.Zero) return;
        _startedAt = _timeProvider.GetTimestamp();
        _isRunning = true;
    }

    public void Pause()
    {
        _remaining = Remaining;
        _isRunning = false;
    }

    public void Reset(int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(seconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds, 86400);
        _remaining = TimeSpan.FromSeconds(seconds);
        _isRunning = false;
    }
}
