namespace IELTSExpert.Core.Practice;

/// <summary>Counts the time spent on an exercise, every second.</summary>
/// <remarks>
/// Create it on the thread of the interface with a <see cref="TimeProvider"/> whose timers run there.
/// Its time stamps should stop while the computer sleeps. A computer in standby may still run from time to time, so a single step never counts for more than a few seconds.
/// </remarks>
internal sealed class PracticeClock(TimeProvider time, Action<double> advance) : IDisposable
{
    private const double LongestStep = 5;

    private ITimer? timer;
    private long last;

    public void Start()
    {
        if (timer is not null) return;
        last = time.GetTimestamp();
        timer = time.CreateTimer(_ => Tick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    public void Dispose()
    {
        timer?.Dispose();
        timer = null;
    }

    private void Tick()
    {
        // The timer may already have scheduled a tick when it was stopped.
        if (timer is null) return;
        var now = time.GetTimestamp();
        var seconds = time.GetElapsedTime(last, now).TotalSeconds;
        last = now;
        advance(Math.Clamp(seconds, 0, LongestStep));
    }
}
