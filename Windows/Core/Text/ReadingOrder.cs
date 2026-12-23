using System.Globalization;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Text;

/// <summary>Where annotated text appears, from the top of the passage to the last question. The exam lists notes in this order.</summary>
public sealed class ReadingOrder : IComparer<(string Anchor, int Location)>
{
    private readonly Dictionary<string, int> ranks = new(StringComparer.Ordinal);

    /// <param name="unit">Null for writing tasks, whose texts are sorted by number.</param>
    public ReadingOrder(ExamUnit? unit = null)
    {
        if (unit is null) return;
        if (unit.Passage is { } passage)
        {
            Add("title");
            for (var index = 0; index < passage.Paragraphs.Count; index++) Add(Paragraph(index));
        }
        foreach (var group in unit.Groups)
        {
            foreach (var part in new[] { "instructions", "title", "content", "stem" }) Add($"{group.Id}/{part}");
            foreach (var question in group.Questions)
            {
                Add($"{question.Id}/prompt");
                Add($"{question.Id}/option");
            }
            Add($"{group.Id}/option");
        }
    }

    /// <summary>Where the annotations of a paragraph of the passage are stored.</summary>
    public static string Paragraph(int index) => string.Create(CultureInfo.InvariantCulture, $"paragraph/{index}");

    public int Compare((string Anchor, int Location) first, (string Anchor, int Location) second)
    {
        var order = Rank(first.Anchor).CompareTo(Rank(second.Anchor));
        if (order == 0) order = CompareNumbers(first.Anchor, second.Anchor);
        return order == 0 ? first.Location.CompareTo(second.Location) : order;
    }

    private void Add(string anchor) => ranks.TryAdd(anchor, ranks.Count);

    /// <summary>An anchor such as "group/content/2/1.0" belongs to the longest known beginning.</summary>
    private int Rank(string anchor)
    {
        for (var length = anchor.Length; length >= 0; length = anchor.LastIndexOf('/', Math.Max(0, length - 1)))
        {
            if (ranks.TryGetValue(anchor[..length], out var rank)) return rank;
            if (length == 0) break;
        }
        return int.MaxValue;
    }

    /// <summary>Positions inside tables and lists are numbers, so 10 comes after 9.</summary>
    private static int CompareNumbers(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                var (first, second) = (Number(a, ref i), Number(b, ref j));
                if (first != second) return first.CompareTo(second);
            }
            else if (a[i] != b[j]) return a[i].CompareTo(b[j]);
            else (i, j) = (i + 1, j + 1);
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    private static decimal Number(string text, ref int index)
    {
        var value = 0m;
        for (; index < text.Length && char.IsAsciiDigit(text[index]); index++) value = value * 10 + (text[index] - '0');
        return value;
    }
}
