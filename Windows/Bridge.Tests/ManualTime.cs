namespace IELTSExpert.Core.Tests;

/// <summary>A clock that only moves when a test says so. Timers run during <see cref="Advance"/>, on the thread of the test.</summary>
internal sealed class ManualTime : TimeProvider
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

    private readonly List<ManualTimer> timers = [];
    private TimeSpan elapsed;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => elapsed.Ticks;
    public override DateTimeOffset GetUtcNow() => Start + elapsed;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, () => callback(state));
        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(double seconds)
    {
        var target = elapsed + TimeSpan.FromSeconds(seconds);
        while (timers.Where(timer => timer.Due <= target).MinBy(timer => timer.Due) is { } next)
        {
            elapsed = next.Due!.Value;
            next.Run();
        }
        elapsed = target;
    }

    /// <summary>The computer was busy or half asleep: time passes, but every timer runs only once.</summary>
    public void Jump(double seconds)
    {
        elapsed += TimeSpan.FromSeconds(seconds);
        foreach (var timer in timers.Where(timer => timer.Due <= elapsed).ToList()) timer.Run();
    }

    private sealed class ManualTimer : ITimer
    {
        private readonly ManualTime time;
        private readonly Action action;
        private TimeSpan period;

        public ManualTimer(ManualTime time, Action action)
        {
            this.time = time;
            this.action = action;
            time.timers.Add(this);
        }

        public TimeSpan? Due { get; private set; }

        public void Run()
        {
            Due = period > TimeSpan.Zero ? time.elapsed + period : null;
            action();
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            this.period = period;
            Due = dueTime < TimeSpan.Zero ? null : time.elapsed + dueTime;
            return true;
        }

        public void Dispose()
        {
            Due = null;
            time.timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
