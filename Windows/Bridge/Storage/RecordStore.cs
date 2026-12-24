namespace IELTSExpert.Core;

/// <summary>The records of one question pack: attempts, mistakes, annotations, essays and spelling.</summary>
/// <remarks>Failures don't throw. They are reported by the database, and the functions that change something return false.</remarks>
public sealed class RecordStore
{
    private readonly RecordDatabase database;

    public RecordStore(RecordDatabase database, string packId)
    {
        this.database = database;
        Core = new CoreRecordStore(database.Core, packId);
        PackId = packId;
    }

    /// <summary>See <see cref="RecordDatabase.Changed"/>.</summary>
    public event Action<RecordKinds>? Changed
    {
        add => database.Changed += value;
        remove => database.Changed -= value;
    }

    public string PackId { get; }

    internal CoreRecordStore Core { get; }

    internal SyncGroup Group => database.Group;

    // MARK: Attempts and mistakes

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Attempt> Attempts() => Call(core => core.Attempts());

    public Attempt? Attempt(Guid id) => Call(core => core.Attempt(id));

    public bool DeleteAttempt(Guid id) => Call(core => core.DeleteAttempt(id));

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Mistake> Mistakes() => Call(core => core.Mistakes());

    /// <summary>The number of mistakes that are not mastered yet.</summary>
    public int OpenMistakeCount() => Call(core => core.OpenMistakeCount());

    public bool SetMastered(long mistakeId, bool isMastered) => Call(core => core.SetMastered(mistakeId, isMastered));

    // MARK: Annotations

    /// <summary>In the order they were made.</summary>
    public IReadOnlyList<Annotation> Annotations(string unitId) => Call(core => core.Annotations(unitId));

    /// <summary>Highlights a part of a text, or adds a note to it. Highlights without a note merge with it when they overlap.</summary>
    /// <param name="text">The whole text at the anchor.</param>
    /// <returns>The id of the new annotation; null when it couldn't be saved.</returns>
    public long? Annotate(string unitId, string anchor, TextSpan range, TextContent text, string? note) => Call(core => core.Annotate(unitId, anchor, range, text.Text, note));

    /// <param name="note">Null leaves a highlight without a text.</param>
    public bool UpdateNote(long annotationId, string? note) => Call(core => core.UpdateNote(annotationId, note));

    public bool DeleteAnnotation(long id) => Call(core => core.DeleteAnnotation(id));

    // MARK: Essays and spelling

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Essay> Essays() => Call(core => core.Essays());

    public Essay? Essay(Guid id) => Call(core => core.Essay(id));

    public bool DeleteEssays(IEnumerable<Guid> ids) => Call(core => core.DeleteEssays([.. ids]));

    public IReadOnlyList<SpellingRecord> Spelling() => Call(core => core.Spelling());

    /// <summary>Reading can fail as well, so every use of the records is followed by a look at what is different.</summary>
    internal T Call<T>(Func<CoreRecordStore, T> call)
    {
        Group.Thread.Verify();
        var result = call(Core);
        Group.Sync();
        return result;
    }
}
