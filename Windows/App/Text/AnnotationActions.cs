using IELTSExpert.Core.Text;

namespace IELTSExpert.Text;

/// <summary>A highlight, or a note if it has text. The text of a new note is empty.</summary>
public sealed record AnnotationMark(long Id, TextSpan Range, string? Note);

/// <summary>What the text does with annotations. Pages without them, such as the library, have none.</summary>
public interface IAnnotationActions
{
    void Add(string anchor, TextSpan range, TextContent content, string? note);

    void Update(long id, string? note);

    void Delete(long id);

    /// <summary>Shows a note in the panel of the exam style.</summary>
    void Open(long id);
}

public enum AnnotationActionKind
{
    Note,
    Highlight,
    Delete,
}

/// <summary>One of the actions shown after selecting text or clicking an existing highlight.</summary>
public sealed record AnnotationAction(AnnotationActionKind Kind, string Title, Action Perform)
{
    public string Id => $"annotate-{Kind.ToString().ToLowerInvariant()}";
}
