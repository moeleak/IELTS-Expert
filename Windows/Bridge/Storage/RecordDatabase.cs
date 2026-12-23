namespace IELTSExpert.Core;

/// <summary>The file with the records of all question packs.</summary>
public sealed class RecordDatabase : IDisposable
{
    private ulong failures;
    private bool isClosed;

    /// <exception cref="RecordException">The records can't be opened. They are never replaced, so that they aren't lost.</exception>
    public RecordDatabase(string path) => Core = new CoreRecordDatabase(path);

    /// <summary>Records could not be saved or read. The message is in the interface language.</summary>
    public event Action<string>? Failed;

    internal CoreRecordDatabase Core { get; }

    /// <summary>Close every exercise first, because they save their answers.</summary>
    public void Dispose()
    {
        if (isClosed) return;
        isClosed = true;
        Core.Close();
        Core.Dispose();
    }

    /// <param name="count">How often something has failed so far.</param>
    internal void ReportFailures(ulong count)
    {
        if (count == failures || isClosed) return;
        failures = count;
        if (Core.LastFailure() is { } message) Failed?.Invoke(message);
    }
}
