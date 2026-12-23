namespace IELTSExpert.Core;

/// <summary>Ranges of text in UTF-16 units, as stored with annotations.</summary>
public static class TextRanges
{
    extension(TextSpan span)
    {
        public int End => span.Start + span.Length;
        public bool IsEmpty => span.Length == 0;

        public static TextSpan Between(int start, int end) => new(start, Math.Max(0, end - start));

        public bool Contains(int offset) => offset >= span.Start && offset < span.End;

        /// <summary>The common part; empty when there is none.</summary>
        public TextSpan Intersect(TextSpan other)
        {
            var start = Math.Max(span.Start, other.Start);
            return TextSpan.Between(start, Math.Min(span.End, other.End));
        }

        /// <summary>The smallest range that covers both.</summary>
        public TextSpan Union(TextSpan other) => TextSpan.Between(Math.Min(span.Start, other.Start), Math.Max(span.End, other.End));
    }

    extension(EvidenceRequest evidence)
    {
        public bool Contains(int? sentence) => sentence >= evidence.First && sentence <= evidence.Last;
    }

    extension(TextContent)
    {
        /// <summary>Stands for a blank in the text.</summary>
        public static char BlankCharacter => '\uFFFC';

        /// <summary>A text without blanks.</summary>
        public static TextContent From(string text) => TextContent.From([new Inline.Text(text, new InlineStyle())]);

        public static TextContent From(IEnumerable<Inline> inlines) => CoreMethods.TextContent([.. inlines]);
    }
}
