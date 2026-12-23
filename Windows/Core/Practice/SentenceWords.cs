using IELTSExpert.Core.Model;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Practice;

/// <summary>Where the words of a sentence are in its text.</summary>
public sealed class SentenceWords
{
    private readonly TextSpan?[] ranges;

    public SentenceWords(TranscriptSentence sentence)
    {
        ranges = new TextSpan?[sentence.Words.Count];
        var end = 0;
        foreach (var (index, word) in sentence.Words.Index())
        {
            var text = word.Text.Trim();
            var start = text.Length == 0 ? -1 : sentence.Text.IndexOf(text, end, StringComparison.Ordinal);
            // The text may be written in another way than the words. Then this word can't be highlighted.
            if (start < 0) continue;
            ranges[index] = new TextSpan(start, text.Length);
            end = start + text.Length;
        }
    }

    public TextSpan? RangeOf(int word) => word >= 0 && word < ranges.Length ? ranges[word] : null;

    /// <summary>The word at a place in the text. The space after a word belongs to it.</summary>
    public int? WordAt(int offset)
    {
        int? found = null;
        for (var word = 0; word < ranges.Length; word++)
        {
            if (ranges[word] is not { } range) continue;
            if (range.Start > offset) break;
            found = word;
        }
        return found;
    }
}
