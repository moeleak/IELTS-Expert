using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace IELTSExpert.Platform;

/// <summary>Timers that run on the thread of the interface, and time stamps that stop while the computer sleeps.</summary>
public sealed partial class InterfaceTime(DispatcherQueue queue) : TimeProvider
{
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        QueryUnbiasedInterruptTimePrecise(out var time);
        return (long)time;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(queue.CreateTimer(), () => callback(state));
        timer.Change(dueTime, period);
        return timer;
    }

    [LibraryImport("kernelbase.dll")]
    private static partial void QueryUnbiasedInterruptTimePrecise(out ulong time);

    private sealed partial class Timer : ITimer
    {
        private static readonly TimeSpan Shortest = TimeSpan.FromMilliseconds(1);

        private readonly DispatcherQueueTimer timer;
        private TimeSpan period;
        private bool isFirst;

        public Timer(DispatcherQueueTimer timer, Action callback)
        {
            this.timer = timer;
            timer.Tick += (_, _) =>
            {
                if (isFirst)
                {
                    isFirst = false;
                    if (period == Timeout.InfiniteTimeSpan) timer.Stop();
                    else timer.Interval = period;
                }
                callback();
            };
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            timer.Stop();
            if (dueTime == Timeout.InfiniteTimeSpan) return true;
            this.period = period == Timeout.InfiniteTimeSpan || period > Shortest ? period : Shortest;
            isFirst = true;
            timer.Interval = dueTime > Shortest ? dueTime : Shortest;
            timer.Start();
            return true;
        }

        public void Dispose() => timer.Stop();

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
