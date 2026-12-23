using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Practice;

/// <summary>The notes panel of the exam style: whether it is open, what it lists, and which note gets the cursor next.</summary>
public sealed partial class ExamNotes : ObservableObject, IDisposable
{
    private readonly IReadOnlyList<NoteList.Source> sources;
    private readonly RecordStore store;

    public ExamNotes(IReadOnlyList<NoteList.Source> sources, RecordStore store)
    {
        this.sources = sources;
        this.store = store;
        Items = NoteList.Read(sources, store);
        store.Changed += OnStoreChanged;
    }

    [ObservableProperty]
    public partial bool IsPresented { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<NoteList.Item> Items { get; private set; }

    /// <summary>The note to write next. Its row takes the cursor as soon as it appears, and then calls <see cref="Focused"/>.</summary>
    [ObservableProperty]
    public partial long? Requested { get; private set; }

    /// <summary>Opens the panel at a note, after a click on it or when it was just added.</summary>
    public void Open(long id)
    {
        Requested = id;
        IsPresented = true;
    }

    public void Focused() => Requested = null;

    /// <summary>A note may be empty here. In the native appearance, clearing the text turns it into a highlight.</summary>
    public void Write(long id, string text)
    {
        // The field of a note may report its text once more after the note was deleted.
        if (Items.FirstOrDefault(item => item.Annotation.Id == id) is { } item && item.Annotation.Note != text) store.UpdateNote(id, text);
    }

    public void Delete(long id) => store.DeleteAnnotation(id);

    public void Dispose() => store.Changed -= OnStoreChanged;

    private void OnStoreChanged(RecordKinds kinds)
    {
        if (!kinds.HasFlag(RecordKinds.Annotations)) return;
        var hadNotes = Items.Count > 0;
        Items = NoteList.Read(sources, store);
        // Deleting the last note closes the panel. It can still be opened without notes.
        if (hadNotes && Items.Count == 0) IsPresented = false;
    }
}
