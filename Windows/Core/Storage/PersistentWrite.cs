namespace IELTSExpert.Core.Storage;

/// <summary>
/// Saves something that must not get lost, such as a submitted exam. When it fails, for example because the disk is full, it is tried again until it works.
/// </summary>
internal sealed class PersistentWrite(TimeProvider time) : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private readonly Queue<Func<bool>> pending = [];
    private ITimer? timer;

    /// <summary>True when nothing is waiting.</summary>
    public bool IsDone => pending.Count == 0;

    /// <summary><see cref="IsDone"/> is different now.</summary>
    public event Action? Changed;

    /// <param name="write">Returns whether it worked. A failure must have changed nothing.</param>
    public void Run(Func<bool> write)
    {
        if (write()) return;
        pending.Enqueue(write);
        timer ??= time.CreateTimer(_ => Retry(), null, Interval, Interval);
        Changed?.Invoke();
    }

    /// <summary>Tries for the last time.</summary>
    public void Dispose()
    {
        Retry();
        timer?.Dispose();
        timer = null;
    }

    private void Retry()
    {
        if (IsDone) return;
        while (pending.TryPeek(out var write) && write()) pending.Dequeue();
        if (!IsDone) return;
        timer?.Dispose();
        timer = null;
        Changed?.Invoke();
    }
}
