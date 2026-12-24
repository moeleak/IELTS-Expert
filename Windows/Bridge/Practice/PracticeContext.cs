namespace IELTSExpert.Core;

/// <summary>Opens every kind of exercise of a question pack.</summary>
/// <remarks>Opening may have to download something. Everything that was opened keeps the pack open, and has to be disposed of.</remarks>
public sealed class PracticeContext
{
    private readonly CorePracticeContext core;
    private readonly AudioOutputs outputs;
    private readonly TimeProvider time;

    /// <param name="audio">Creates the sound output.</param>
    /// <param name="time">Its timers run on the thread of the interface.</param>
    public PracticeContext(LibraryContent content, RecordStore store, CreateAudioOutput audio, TimeProvider time)
    {
        core = new CorePracticeContext(content, store.Core);
        outputs = new AudioOutputs(audio, store.Group);
        this.time = time;
        Content = content;
        Store = store;
    }

    public LibraryContent Content { get; }
    public RecordStore Store { get; }

    // MARK: Lists

    public IReadOnlyList<HistoryRow> HistoryRows() => Store.Call(records => CoreMethods.HistoryRows(Content, records));

    /// <param name="subject">Null for all.</param>
    public IReadOnlyList<MistakeGroup> MistakeGroups(Subject? subject, bool includesMastered) => Store.Call(records => CoreMethods.MistakeGroups(Content, records, subject, includesMastered));

    // MARK: Mock exams

    /// <summary>The units of the pack that fit a part of the paper of a mock exam.</summary>
    /// <param name="part">Counts from 1.</param>
    public IReadOnlyList<PaperChoice> PaperChoices(Subject subject, int part) => Store.Call(_ => core.PaperChoices(subject, part));

    /// <summary>Draws one unit at random for each part of a mock exam, preferring ones that haven't been done. Null when the pack has no unit for a part.</summary>
    public IReadOnlyList<string>? DrawPaper(Subject subject) => Store.Call(_ => core.DrawPaper(subject));

    // MARK: Opening

    /// <summary>What has to be downloaded before an activity can begin. Null when its attempt no longer exists.</summary>
    public IReadOnlyList<string>? Paths(Activity activity) => Store.Call(_ => core.ActivityPaths(activity));

    /// <summary>Continues the unfinished attempt of a unit. Without one, reviews the last submitted attempt, or starts the first one.</summary>
    public Task<ExamRun> ExerciseAsync(string unitId, CancellationToken cancellation = default) => OpenAsync(stop => core.Exercise(unitId, outputs, stop), Run, cancellation);

    /// <summary>Continues the unfinished attempt of a unit, or starts a new one.</summary>
    public Task<ExamRun> PracticeAsync(string unitId, CancellationToken cancellation = default) => OpenAsync(stop => core.Practice(unitId, outputs, stop), Run, cancellation);

    /// <summary>Starts a mock exam in listening or reading with one unit for each part.</summary>
    public Task<ExamRun> MockAsync(Subject subject, IEnumerable<string> unitIds, CancellationToken cancellation = default) => OpenAsync(stop => core.Mock(subject, [.. unitIds], outputs, stop), Run, cancellation);

    /// <summary>Continues an unsubmitted attempt or reviews a submitted one.</summary>
    public Task<ExamRun> ResumeAsync(Guid attemptId, CancellationToken cancellation = default) => OpenAsync(stop => core.Resume(attemptId, outputs, stop), Run, cancellation);

    /// <summary>Shows a mistake with its explanation.</summary>
    public Task<ExamRun> MistakeAsync(string unitId, int number, string response, CancellationToken cancellation = default) => OpenAsync(stop => core.Mistake(unitId, number, response, outputs, stop), Run, cancellation);

    /// <summary>A practice with one task, which continues its draft, or a mock exam with both.</summary>
    public Task<WritingRun> WritingAsync(IEnumerable<string> unitIds, bool isMock, CancellationToken cancellation = default) =>
        OpenAsync(stop => core.Writing([.. unitIds], isMock, stop), run => new WritingRun(run, Store, time), cancellation);

    public Task<IntensiveRun> IntensiveAsync(string unitId, CancellationToken cancellation = default) => OpenAsync(stop => core.Intensive(unitId, outputs, stop), run => new IntensiveRun(run, Store.Group, time), cancellation);

    public Task<SpellingRun> SpellingAsync(string unitId, CancellationToken cancellation = default) => OpenAsync(stop => core.Spelling(unitId, outputs, stop), run => new SpellingRun(run, Store.Group), cancellation);

    /// <summary>Every word that was misspelled and not yet spelled correctly.</summary>
    public Task<SpellingRun> SpellingMistakesAsync(CancellationToken cancellation = default) => OpenAsync(stop => core.SpellingMistakes(outputs, stop), run => new SpellingRun(run, Store.Group), cancellation);

    public Task<RecallDocument> RecallAsync(string unitId, CancellationToken cancellation = default) => Cancelling.RunAsync(stop => core.Recall(unitId, stop), cancellation);

    private ExamRun Run(CoreExamRun run) => new(run, Store, time);

    private async Task<T> OpenAsync<TCore, T>(Func<Cancellation, Task<TCore>> open, Func<TCore, T> wrap, CancellationToken cancellation) where T : IDisposable
    {
        var run = wrap(await Cancelling.RunAsync(open, cancellation));
        // It has read the records.
        Store.Group.Sync();
        if (!cancellation.IsCancellationRequested) return run;
        // Nobody waits for it any more.
        run.Dispose();
        throw new OperationCanceledException(cancellation);
    }
}
