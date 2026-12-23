namespace IELTSExpert.Core;

/// <summary>A single writing practice, or a mock exam with Tasks 1 and 2.</summary>
public sealed class WritingRun : CoreMirror<CoreWritingRun, WritingRunState>, IDisposable
{
    private readonly HalfTexts<int> halves = new();
    private readonly ITimer clock;

    internal WritingRun(CoreWritingRun core, RecordStore store, TimeProvider time) : base(store.Group, core, core => core.Revision(), core => core.State())
    {
        Notes = new ExamNotes(core.Notes(), store.Group);
        Store = store;
        Tasks = core.Tasks();
        IsMock = core.IsMock();
        Limit = core.Limit();
        PackId = core.PackId();
        clock = time.CreateTimer(_ => Call(core => core.Tick()), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    public IReadOnlyList<WritingTask> Tasks { get; }
    public bool IsMock { get; }

    /// <summary>In seconds.</summary>
    public double Limit { get; }

    /// <summary>The notes panel of the exam style.</summary>
    public ExamNotes Notes { get; }
    public RecordStore Store { get; }
    public string PackId { get; }

    /// <summary>The place of the task on the screen.</summary>
    public int Index { get => State.Index; set => Call(core => core.SetIndex(value)); }
    public WritingTask Task => Tasks[Index];

    /// <summary>In seconds.</summary>
    public double Elapsed => State.Elapsed;

    /// <summary>In seconds. A practice may go over time; the value is negative then.</summary>
    public double Remaining => State.Remaining;
    public bool IsSubmitted => State.IsSubmitted;

    /// <summary>False while a finished version waits for a disk with free space.</summary>
    public bool IsSaved => State.IsSaved;

    /// <summary>One for each task, as it was typed.</summary>
    public IReadOnlyList<string> Texts => [.. State.Texts.Select((text, index) => halves.Typed(index, text))];
    public IReadOnlyList<int> WordCounts => State.WordCounts;
    public bool CanSubmit => State.CanSubmit;

    /// <summary>The average completion of the word counts, up to 1.</summary>
    public double Progress => State.Progress;

    /// <summary>Changes the text of a task. It is saved once nothing was typed for a second.</summary>
    public void Write(string text, int index)
    {
        halves.Remember(index, text);
        Call(core => core.Write(text, index));
    }

    /// <summary>A task without any text leaves no record.</summary>
    public void Save() => Call(core => core.Save());

    /// <summary>Finishes this version. When it can't be saved, it is tried again until it works.</summary>
    public void Submit() => Call(core => core.Submit());

    /// <summary>Starts a new draft from a finished version; the old version stays in the history.</summary>
    public void StartNewDraft(bool keepsText) => Call(core => core.StartNewDraft(keepsText));

    /// <summary>Leaves without keeping anything.</summary>
    public void Discard() => Call(core => core.Discard());

    /// <summary>Saves and stops everything. Call it when the screen or the app closes.</summary>
    public void Dispose()
    {
        Close(core => core.Close());
        clock.Dispose();
        Notes.Release();
        Store.Group.Sync();
    }
}
