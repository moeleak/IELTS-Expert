using IELTSExpert.Core.Model;
using IELTSExpert.Core.Storage;

namespace IELTSExpert.Core.Text;

/// <summary>The content of the notes panel.</summary>
public static class NoteList
{
    /// <param name="Unit">Null for writing tasks.</param>
    public sealed record Source(string UnitID, int Part, ExamUnit? Unit);

    public sealed record Item(int Part, Annotation Annotation);

    /// <summary>All notes in the order of the text, not of writing, as in the exam.</summary>
    public static IReadOnlyList<Item> Read(IEnumerable<Source> sources, RecordStore store) => [.. sources.SelectMany(source =>
        store.Annotations(source.UnitID).Where(annotation => annotation.Note is not null)
            .OrderBy(annotation => (annotation.Anchor, annotation.Range.Start), new ReadingOrder(source.Unit)).Select(annotation => new Item(source.Part, annotation)))];
}
