using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Text;

/// <summary>Shows the stored annotations of a unit in its texts, and stores new ones.</summary>
internal sealed class AnnotationScope : IAnnotationActions, IDisposable
{
    private readonly RecordStore store;
    private readonly string unitID;
    private readonly ExamNotes? notes;
    private readonly Dictionary<string, AnnotatedText> texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextSpan> evidence = new(StringComparer.Ordinal);
    private ILookup<string, AnnotationMark> marks;

    /// <param name="notes">The panel of the exam style, which shows new notes.</param>
    public AnnotationScope(RecordStore store, string unitID, ExamNotes? notes)
    {
        this.store = store;
        this.unitID = unitID;
        this.notes = notes;
        marks = Read();
        store.Changed += OnStoreChanged;
    }

    public void Register(AnnotatedText text)
    {
        text.Annotations = this;
        texts[text.Anchor] = text;
        Show(text);
    }

    /// <summary>Marks the sentences with the answer, by the anchor of their text.</summary>
    public void ShowEvidence(IEnumerable<(string Anchor, TextSpan Range)> ranges)
    {
        evidence.Clear();
        foreach (var (anchor, range) in ranges) evidence[anchor] = range;
        foreach (var text in texts.Values) Show(text);
    }

    public void Dispose() => store.Changed -= OnStoreChanged;

    // MARK: Actions

    public void Add(string anchor, TextSpan range, TextContent content, string? note)
    {
        if (store.Annotate(unitID, anchor, range, content, note) is { } id && note is not null) notes?.Open(id);
    }

    public void Update(long id, string? note) => store.UpdateNote(id, note);

    public void Delete(long id) => store.DeleteAnnotation(id);

    public void Open(long id) => notes?.Open(id);

    // MARK: Display

    private ILookup<string, AnnotationMark> Read() => store.Annotations(unitID).ToLookup(annotation => annotation.Anchor, annotation => new AnnotationMark(annotation.Id, annotation.Range, annotation.Note), StringComparer.Ordinal);

    private void OnStoreChanged(RecordKinds kinds)
    {
        if (!kinds.HasFlag(RecordKinds.Annotations)) return;
        marks = Read();
        foreach (var text in texts.Values) Show(text);
    }

    private void Show(AnnotatedText text) => text.Show([.. marks[text.Anchor]], evidence.TryGetValue(text.Anchor, out var range) ? range : null);
}
