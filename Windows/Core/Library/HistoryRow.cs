using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Library;

/// <summary>An attempt or essay in the history. Exactly one of <see cref="Attempt"/> and <see cref="Essay"/> is set.</summary>
public sealed record HistoryRow
{
    public required DateTimeOffset Date { get; init; }
    public required string Title { get; init; }
    public required string Kind { get; init; }
    public required string Result { get; init; }
    public string Band { get; init; } = "";

    /// <summary>In seconds.</summary>
    public required double Elapsed { get; init; }
    public Attempt? Attempt { get; init; }
    public Essay? Essay { get; init; }

    public Guid Id => Attempt?.Id ?? Essay!.Id;

    /// <summary>The newest first.</summary>
    public static IReadOnlyList<HistoryRow> Read(LibraryContent content, RecordStore store)
    {
        var attempts = store.Attempts().Select(attempt => new HistoryRow
        {
            Date = attempt.SubmittedAt ?? attempt.UpdatedAt,
            Title = attempt.IsMock ? string.Join(" · ", attempt.UnitIDs.Select(id => content.Exams.GetValueOrDefault(id)?.Title).OfType<string>()) : attempt.Title,
            Kind = attempt.IsMock ? attempt.Subject.MockTitle : attempt.Subject.Label,
            Result = attempt.IsSubmitted ? $"{attempt.Correct} / {attempt.Total}" : L.T("Not submitted"),
            Band = attempt.Band is { } band ? Labels.Band(band) : "",
            Elapsed = attempt.Elapsed,
            Attempt = attempt,
        });
        var essays = store.Essays().Select(essay => new HistoryRow
        {
            Date = essay.SubmittedAt ?? essay.UpdatedAt,
            Title = content.Writing.TryGetValue(essay.UnitID, out var task) ? $"Task {task.Task}: {task.Title}" : Subject.Writing.Label,
            Kind = essay.IsMock ? Subject.Writing.MockTitle : Subject.Writing.Label,
            Result = essay.IsSubmitted ? L.T("%lld words", WordCounter.Count(essay.Text)) : L.T("Draft"),
            Elapsed = essay.Elapsed,
            Essay = essay,
        });
        return [.. attempts.Concat(essays).OrderByDescending(row => row.Date)];
    }
}

/// <summary>The mistakes of one unit.</summary>
public sealed record MistakeGroup(ExamSummary Unit, IReadOnlyList<Mistake> Mistakes)
{
    /// <summary>Units with the most recent mistake come first; their mistakes are sorted by number.</summary>
    /// <param name="subject">Null for both subjects.</param>
    public static IReadOnlyList<MistakeGroup> Read(LibraryContent content, RecordStore store, Subject? subject, bool includesMastered) =>
    [
        .. store.Mistakes()
            // A newer version of the pack may not contain the unit any more.
            .Where(mistake => content.Exams.ContainsKey(mistake.UnitID) && (includesMastered || !mistake.IsMastered) && (subject is null || subject == mistake.Subject))
            .GroupBy(mistake => mistake.UnitID, StringComparer.Ordinal)
            .Select(group => new MistakeGroup(content.Exams[group.Key], [.. group.OrderBy(mistake => mistake.Number)])),
    ];
}
