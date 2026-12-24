namespace IELTSExpert.Core;

/// <summary>Hears on any thread that the library has changed something, and compares the group on the thread of the interface: once for everything that came in the meantime.</summary>
internal sealed class LibraryNotices(SyncGroup group) : LibraryObserver, UpdateObserver
{
    private readonly InterfaceThread thread = group.Thread;
    /// <summary>The library keeps this object for as long as it works, which must not keep the views.</summary>
    private readonly WeakReference<SyncGroup> group = new(group);
    private int isWaiting;

    public void Changed()
    {
        if (Interlocked.Exchange(ref isWaiting, 1) == 1) return;
        thread.Post(() =>
        {
            // What comes from now on may be too late for this comparison.
            Interlocked.Exchange(ref isWaiting, 0);
            if (group.TryGetTarget(out var target)) target.Sync();
        });
    }
}

/// <summary>Passes on how a download proceeds: on the thread of the interface, and only the latest state when it is busy.</summary>
internal sealed class ProgressNotices(IProgress<DownloadProgress> progress, InterfaceThread thread) : ProgressObserver
{
    private DownloadProgress? latest;

    public void Progress(ulong received, ulong total)
    {
        if (Interlocked.Exchange(ref latest, new DownloadProgress(received, total)) is not null) return;
        thread.Post(() => { if (Interlocked.Exchange(ref latest, null) is { } value) progress.Report(value); });
    }
}
