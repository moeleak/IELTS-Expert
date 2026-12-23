namespace IELTSExpert.Core;

/// <summary>
/// Converts between stored offsets, in which a blank is one character, and the pointer offsets of RichTextBlock, which also count the start and end of each element.
/// The highlighters of the control count in a third way; see <see cref="TextContent.HighlighterSpan"/>.
/// </summary>
public sealed class TextMap
{
    /// <summary>Where the control places a part: before its first character, and after its last.</summary>
    public readonly record struct Placement(int Start, int End);

    private readonly List<(TextSpan Stored, Placement Pointer)> pieces;
    private readonly int length;

    /// <param name="content">The text shown in the control.</param>
    /// <param name="placements">The placement of each part, as reported by the control.</param>
    public TextMap(TextContent content, IReadOnlyList<Placement> placements)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(placements.Count, content.Parts.Length);
        pieces = [.. content.Parts.Select(part => part.Span).Zip(placements)];
        length = content.Text.Length;
    }

    /// <summary>The stored offset of a pointer. A pointer between two parts, or beyond the text, belongs to the nearest character.</summary>
    public int StoredOffset(int pointer)
    {
        foreach (var piece in pieces)
        {
            if (pointer <= piece.Pointer.Start) return piece.Stored.Start;
            // A blank or a line break can't be split.
            if (pointer < piece.Pointer.End) return Math.Min(piece.Stored.Start + pointer - piece.Pointer.Start, piece.Stored.End);
        }
        return length;
    }

    public TextSpan StoredSpan(int startPointer, int endPointer) => TextSpan.Between(StoredOffset(startPointer), StoredOffset(endPointer));

    /// <summary>The pointer right before the character at a stored offset, or after the last character.</summary>
    public int PointerOffset(int stored)
    {
        foreach (var piece in pieces)
        {
            if (stored < piece.Stored.End) return piece.Pointer.Start + Math.Max(0, stored - piece.Stored.Start);
        }
        return pieces.Count == 0 ? 0 : pieces[^1].Pointer.End;
    }
}
