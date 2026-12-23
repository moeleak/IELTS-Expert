using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Practice;

public sealed record SpellingEntry(string UnitID, SpellingItem Item)
{
    public string Id => Item.Id;
}

/// <summary>The queue of a spelling drill: missed words go to the end until they are spelled correctly.</summary>
public sealed class SpellingDrill
{
    private readonly HashSet<string> missed = new(StringComparer.Ordinal);
    private readonly List<SpellingEntry> queue;

    public SpellingDrill(IEnumerable<SpellingEntry> entries)
    {
        queue = [.. entries];
        Total = queue.Count;
    }

    public int Total { get; }
    public IReadOnlyList<SpellingEntry> Queue => queue;
    public SpellingEntry? Current => queue.Count > 0 ? queue[0] : null;

    /// <summary>Whether the last answer is correct; null while an answer is expected.</summary>
    public bool? Feedback { get; private set; }
    public int FinishedCount => Total - queue.Count + (Feedback == true ? 1 : 0);
    public int FirstTryCount => Total - missed.Count;

    /// <summary>Returns whether this answer is correct; null if there is already a result.</summary>
    public bool? Check(string answer)
    {
        if (Feedback is not null || Current is not { } entry) return null;
        Feedback = AnswerMatcher.Matches(answer, entry.Item.Answers);
        if (Feedback == false) missed.Add(entry.Id);
        return Feedback;
    }

    public void Advance()
    {
        if (Feedback is not { } isCorrect || Current is not { } entry) return;
        queue.RemoveAt(0);
        if (!isCorrect) queue.Add(entry);
        Feedback = null;
    }
}
