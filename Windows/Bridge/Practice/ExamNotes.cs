namespace IELTSExpert.Core;

/// <summary>The notes panel of the exam style: whether it is open, what it lists, and which note gets the cursor next.</summary>
public sealed class ExamNotes : CoreMirror<CoreExamNotes, ExamNotesState>
{
    private readonly HalfTexts<long> halves = new();

    internal ExamNotes(CoreExamNotes core, SyncGroup group) : base(group, core, core => core.Revision(), core => core.State()) { }

    public bool IsPresented { get => State.IsPresented; set => Call(core => core.SetPresented(value)); }

    /// <summary>In the order of the text, not of writing. For the text of a field, see <see cref="Text"/>.</summary>
    public IReadOnlyList<NoteItem> Items => State.Items;

    /// <summary>The note to write next. Its row takes the cursor as soon as it appears, and then calls <see cref="Focused"/>.</summary>
    public long? Requested => State.Requested;

    public string Text(NoteItem item) => halves.Typed(item.Annotation.Id, item.Annotation.Note ?? "");

    /// <summary>Opens the panel at a note, after a click on it or when it was just added.</summary>
    public void Open(long id) => Call(core => core.Open(id));

    public void Focused() => Call(core => core.Focused());

    /// <summary>A note may be empty here. In the native appearance, clearing the text turns it into a highlight.</summary>
    public void Write(long id, string text)
    {
        halves.Remember(id, text);
        Call(core => core.Write(id, text));
    }

    public void Delete(long id) => Call(core => core.Delete(id));

    /// <summary>They end with their run.</summary>
    internal void Release() => Close();
}
