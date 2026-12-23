using System.Text;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Practice;

public enum DictationState
{
    Correct,
    Missed,
    Extra,
}

public readonly record struct DictationWord(string Text, DictationState State);

/// <summary>The result of a dictation: aligns the input with the sentence word by word.</summary>
public static class Dictation
{
    public static IReadOnlyList<DictationWord> Compare(string input, string reference)
    {
        var expected = Words(reference);
        var typed = Words(input);
        var (missed, extra) = Difference([.. expected.Select(Key)], [.. typed.Select(Key)]);
        var result = new List<DictationWord>();
        for (int i = 0, j = 0; i < expected.Count || j < typed.Count;)
        {
            if (i < expected.Count && missed.Contains(i)) result.Add(new DictationWord(expected[i++], DictationState.Missed));
            else if (j < typed.Count && extra.Contains(j)) result.Add(new DictationWord(typed[j++], DictationState.Extra));
            else
            {
                result.Add(new DictationWord(expected[i++], DictationState.Correct));
                j++;
            }
        }
        return result;
    }

    private static List<string> Words(string text) => [.. Characters.Words(text).Where(word => Key(word).Length > 0)];

    /// <summary>Ignores case, punctuation and curly quotes.</summary>
    private static string Key(string word) => string.Concat(word.Normalize(NormalizationForm.FormC).ToLowerInvariant().EnumerateRunes().Where(Characters.IsLetterOrNumber));

    /// <summary>The shortest difference, found with the algorithm of Myers. Of several equally short ones, it puts missed words before extra ones.</summary>
    /// <returns>The positions removed from <paramref name="old"/>, and those inserted in <paramref name="current"/>.</returns>
    private static (HashSet<int> Removed, HashSet<int> Inserted) Difference(string[] old, string[] current)
    {
        // The furthest position on each diagonal k = x − y, for every number of edits.
        var trace = new List<Dictionary<int, int>>();
        var furthest = new Dictionary<int, int> { [1] = 0 };
        for (var isFound = false; !isFound;)
        {
            var edits = trace.Count;
            var previous = furthest;
            trace.Add(previous);
            furthest = [];
            for (var k = -edits; k <= edits && !isFound; k += 2)
            {
                var x = ComesFromAbove(previous, k, edits) ? previous[k + 1] : previous[k - 1] + 1;
                var y = x - k;
                while (x < old.Length && y < current.Length && old[x] == current[y]) (x, y) = (x + 1, y + 1);
                furthest[k] = x;
                isFound = x >= old.Length && y >= current.Length;
            }
        }

        HashSet<int> removed = [], inserted = [];
        var (endX, endY) = (old.Length, current.Length);
        for (var edits = trace.Count - 1; edits > 0; edits--)
        {
            var previous = trace[edits];
            var k = endX - endY;
            var isInsertion = ComesFromAbove(previous, k, edits);
            var previousK = isInsertion ? k + 1 : k - 1;
            endX = previous[previousK];
            endY = endX - previousK;
            if (isInsertion) inserted.Add(endY);
            else removed.Add(endX);
        }
        return (removed, inserted);
    }

    private static bool ComesFromAbove(Dictionary<int, int> previous, int k, int edits) => k == -edits || k != edits && previous[k - 1] < previous[k + 1];
}
