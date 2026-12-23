using System.Text;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Text;

/// <summary>
/// A piece of annotatable text: the joined string and its parts.
/// Each blank takes one character, so annotation ranges don't change when questions are answered.
/// </summary>
public sealed class TextContent
{
    public const char BlankCharacter = '\uFFFC';

    /// <summary>A run of text with one style, a line break or a blank, and its place in <see cref="Text"/>.</summary>
    public readonly record struct Part(Inline Inline, TextSpan Span);

    public TextContent(string text) : this([new Inline.Text(text)]) { }

    public TextContent(IEnumerable<Inline> inlines)
    {
        var joined = new StringBuilder();
        var parts = new List<Part>();
        foreach (var inline in inlines)
        {
            var piece = inline switch
            {
                Inline.Text text => text.Value,
                Inline.LineBreak => "\n",
                _ => BlankCharacter.ToString(),
            };
            if (piece.Length == 0) continue;
            parts.Add(new Part(inline, new TextSpan(joined.Length, piece.Length)));
            joined.Append(piece);
        }
        Text = joined.ToString();
        Parts = parts;
    }

    public string Text { get; }
    public IReadOnlyList<Part> Parts { get; }
    public int Length => Text.Length;
    public IEnumerable<int> Blanks => Parts.Select(part => part.Inline).Blanks();

    /// <summary>The selected text, with blanks written as underscores.</summary>
    public string Quote(TextSpan range)
    {
        var visible = range.Intersect(new TextSpan(0, Length));
        return Text.Substring(visible.IsEmpty ? 0 : visible.Start, visible.Length)
            .Replace(BlankCharacter.ToString(), "____", StringComparison.Ordinal).Replace('\n', ' ');
    }

    /// <summary>The range for a highlighter of RichTextBlock, which doesn't count blanks. It is cut to the text; null when it covers no characters.</summary>
    public TextSpan? HighlighterSpan(TextSpan range)
    {
        var visible = range.Intersect(new TextSpan(0, Length));
        var start = visible.Start - BlanksBefore(visible.Start);
        var span = TextSpan.Between(start, visible.End - BlanksBefore(visible.End));
        return visible.IsEmpty || span.IsEmpty ? null : span;
    }

    private int BlanksBefore(int offset) => Parts.Count(part => part.Inline is Inline.Blank && part.Span.Start < offset);
}
