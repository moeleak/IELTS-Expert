namespace IELTSExpert.Core;

/// <summary>What has changed, so that a screen reads only what it shows.</summary>
[Flags]
public enum RecordKinds
{
    None = 0,
    Attempts = 1,
    Mistakes = 2,
    Annotations = 4,
    Essays = 8,
    Spelling = 16,
}

/// <summary>The file with the records of all question packs.</summary>
public sealed class RecordDatabase : IMirror, IDisposable
{
    private RecordRevisions revisions;
    private RecordKinds changes;
    private bool hasFailed;
    private bool isClosed;

    /// <exception cref="RecordException">The records can't be opened. They are never replaced, so that they aren't lost.</exception>
    public RecordDatabase(string path)
    {
        Core = new CoreRecordDatabase(path);
        revisions = Core.Revisions();
        Group = new SyncGroup(InterfaceThread.Current);
        Group.Add(this);
    }

    /// <summary>Something else is stored now, for any question pack.</summary>
    public event Action<RecordKinds>? Changed;

    /// <summary>Records could not be saved or read. The message is in the interface language.</summary>
    public event Action<string>? Failed;

    internal CoreRecordDatabase Core { get; }

    /// <summary>The records and every open exercise. After an update an exercise may still use the old version of a pack, while the lists already show the new one.</summary>
    internal SyncGroup Group { get; }

    /// <summary>Close every exercise first, because they save their answers.</summary>
    public void Dispose()
    {
        if (isClosed) return;
        isClosed = true;
        Core.Close();
        Core.Dispose();
    }

    void IMirror.Read()
    {
        if (isClosed) return;
        var latest = Core.Revisions();
        if (latest == revisions) return;
        changes |= (latest.Attempts != revisions.Attempts ? RecordKinds.Attempts : 0)
            | (latest.Mistakes != revisions.Mistakes ? RecordKinds.Mistakes : 0)
            | (latest.Annotations != revisions.Annotations ? RecordKinds.Annotations : 0)
            | (latest.Essays != revisions.Essays ? RecordKinds.Essays : 0)
            | (latest.Spelling != revisions.Spelling ? RecordKinds.Spelling : 0);
        hasFailed |= latest.Failures != revisions.Failures;
        revisions = latest;
    }

    void IMirror.Announce()
    {
        if (hasFailed)
        {
            hasFailed = false;
            if (!isClosed && Core.LastFailure() is { } message) Failed?.Invoke(message);
        }
        if (changes == RecordKinds.None) return;
        var kinds = changes;
        changes = RecordKinds.None;
        Changed?.Invoke(kinds);
    }
}
