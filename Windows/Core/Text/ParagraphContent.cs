using System.Text;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Text;

/// <summary>The whole text of a paragraph and the position of each sentence in it.</summary>
public sealed class ParagraphContent
{
    private readonly List<(int Index, TextSpan Range)> sentences = [];

    public ParagraphContent(PassageParagraph paragraph)
    {
        var text = new StringBuilder();
        foreach (var sentence in paragraph.Sentences)
        {
            if (text.Length > 0) text.Append(' ');
            if (sentence.Index is { } index) sentences.Add((index, new TextSpan(text.Length, sentence.Text.Length)));
            text.Append(sentence.Text);
        }
        Text = text.ToString();
    }

    public string Text { get; }

    /// <summary>The range covering the sentences from <paramref name="first"/> to <paramref name="last"/>, or null if there is none.</summary>
    public TextSpan? Range(int first, int last)
    {
        TextSpan? range = null;
        foreach (var sentence in sentences.Where(sentence => sentence.Index >= first && sentence.Index <= last)) range = range?.Union(sentence.Range) ?? sentence.Range;
        return range;
    }
}
