namespace BaboJUPulse.Core.Tests;

/// <summary>
/// A deterministic clock and timer source for tests. Advancing the clock fires due
/// timers synchronously; no wall-clock waiting or sleeping is involved.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<ManualTimer> _timers = new();
    private DateTimeOffset _utcNow;
    private long _timestamp;

    public ManualTimeProvider(DateTimeOffset start)
    {
        _utcNow = start;
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _utcNow;
        }
    }

    public override long GetTimestamp()
    {
        lock (_gate)
        {
            return _timestamp;
        }
    }

    internal bool HasPendingTimer(TimeSpan dueIn)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dueIn, TimeSpan.Zero);

        lock (_gate)
        {
            var target = _timestamp + dueIn.Ticks;
            foreach (var timer in _timers)
            {
                if (timer.HasDueTimestamp(target))
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal int CountPendingTimers(TimeSpan dueIn)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dueIn, TimeSpan.Zero);

        lock (_gate)
        {
            var target = _timestamp + dueIn.Ticks;
            return _timers.Count(timer => timer.HasDueTimestamp(target));
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);

        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);

        List<ManualTimer> due;
        lock (_gate)
        {
            _utcNow = _utcNow.Add(duration);
            _timestamp += duration.Ticks;
            due = CollectDueTimers();
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    public void SetUtcNow(DateTimeOffset value)
    {
        lock (_gate)
        {
            _utcNow = value;
        }
    }

    private List<ManualTimer> CollectDueTimers()
    {
        var due = new List<ManualTimer>();
        foreach (var timer in _timers.ToArray())
        {
            if (!timer.IsDue(_timestamp))
            {
                continue;
            }

            if (timer.Reschedule(_timestamp))
            {
                continue;
            }

            _timers.Remove(timer);
            due.Add(timer);
        }

        return due;
    }

    private sealed class ManualTimer : ITimer
    {
        private readonly ManualTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private long _dueTimestamp;
        private long _periodTicks;
        private bool _disposed;

        public ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state)
        {
            _owner = owner;
            _callback = callback;
            _state = state;
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_owner._gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                _periodTicks = period == Timeout.InfiniteTimeSpan ? 0 : period.Ticks;
                _dueTimestamp = dueTime == Timeout.InfiniteTimeSpan
                    ? long.MaxValue
                    : _owner._timestamp + dueTime.Ticks;

                if (!_owner._timers.Contains(this))
                {
                    _owner._timers.Add(this);
                }

                return true;
            }
        }

        public void Dispose()
        {
            lock (_owner._gate)
            {
                _disposed = true;
                _owner._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        public bool IsDue(long timestamp) => timestamp >= _dueTimestamp;

        public bool HasDueTimestamp(long timestamp) => _dueTimestamp == timestamp;

        public bool Reschedule(long timestamp)
        {
            if (_periodTicks <= 0)
            {
                return false;
            }

            do
            {
                _dueTimestamp += _periodTicks;
            }
            while (_dueTimestamp <= timestamp);

            return true;
        }

        public void Fire() => _callback(_state);
    }
}
