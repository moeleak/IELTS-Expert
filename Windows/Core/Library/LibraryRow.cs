using System.Globalization;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Storage;

namespace IELTSExpert.Core.Library;

public enum RowStatus
{
    New,
    InProgress,
    Done,
}

/// <summary>A row of the library, shared by all sections.</summary>
public sealed record LibraryRow
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string TitleZh { get; init; } = "";

    /// <summary>The part, passage or task; 0 when the pack doesn't say.</summary>
    public int Part { get; init; }
    public IReadOnlyList<string> Kinds { get; init; } = [];
    public int Count { get; init; }

    /// <summary>In percent; null without data.</summary>
    public double? Accuracy { get; init; }
    public RowStatus Status { get; init; }

    /// <summary>The latest score, such as "8/10".</summary>
    public string Result { get; init; } = "";
    public bool IsDownloaded { get; init; }
    public IReadOnlySet<string> Albums { get; init; } = new HashSet<string>();

    public string KindsLabel => L.List(Kinds);

    public bool Matches(string query) => query.Length == 0 || Search.Contains(Title, query) || Search.Contains(TitleZh, query);

    public static string StatusLabel(RowStatus status) => status switch
    {
        RowStatus.New => L.T("Not Started"),
        RowStatus.InProgress => L.T("In Progress"),
        _ => L.T("Completed"),
    };
}

/// <summary>Searching and sorting as people expect it in the interface language.</summary>
public static class Search
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;

    /// <summary>Ignores case and accents.</summary>
    public static bool Contains(string text, string query) => L.Culture.CompareInfo.IndexOf(text, query, Loose) >= 0;

    /// <summary>Test 10 comes after Test 9.</summary>
    public static int Compare(string a, string b)
    {
        var order = L.Culture.CompareInfo.Compare(a, b, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);
        return order == 0 ? string.CompareOrdinal(a, b) : order;
    }
}

/// <summary>Filters of the list.</summary>
public sealed record LibraryFilter
{
    public string Query { get; init; } = "";
    public string? Album { get; init; }
    public int? Part { get; init; }
    public string? Kind { get; init; }
    public RowStatus? Status { get; init; }

    public bool IsActive => Album is not null || Part is not null || Kind is not null || Status is not null;

    public bool Includes(LibraryRow row) => (Album is null || row.Albums.Contains(Album)) && (Part is null || Part == row.Part) && (Kind is null || row.Kinds.Contains(Kind))
        && (Status is null || Status == row.Status) && row.Matches(Query);

    /// <summary>Keeps the search text.</summary>
    public LibraryFilter Cleared() => new() { Query = Query };
}

public enum LibraryColumn
{
    Title,
    Part,
    Kind,
    Accuracy,
    Status,
}

/// <summary>The order of the list. Rows that are equal in this column are sorted by part and title.</summary>
public sealed record LibraryOrder(LibraryColumn Column = LibraryColumn.Part, bool IsDescending = false) : IComparer<LibraryRow>
{
    /// <summary>A click on a header sorts by it; another click reverses the order.</summary>
    public LibraryOrder Clicked(LibraryColumn column) => new(column, column == Column && !IsDescending);

    public int Compare(LibraryRow? a, LibraryRow? b)
    {
        if (a is null || b is null) return Comparer<bool>.Default.Compare(a is not null, b is not null);
        var order = Column switch
        {
            LibraryColumn.Title => Search.Compare(a.Title, b.Title),
            LibraryColumn.Part => a.Part.CompareTo(b.Part),
            LibraryColumn.Kind => Search.Compare(a.KindsLabel, b.KindsLabel),
            LibraryColumn.Accuracy => (a.Accuracy ?? -1).CompareTo(b.Accuracy ?? -1),
            _ => a.Status.CompareTo(b.Status),
        };
        if (order != 0) return IsDescending ? -order : order;
        order = a.Part.CompareTo(b.Part);
        if (order == 0) order = Search.Compare(a.Title, b.Title);
        return order == 0 ? string.CompareOrdinal(a.Id, b.Id) : order;
    }
}

/// <summary>Reads the rows of each section from the catalog and the records.</summary>
public static class LibraryRows
{
    public static IReadOnlyList<LibraryRow> Read(SidebarSection section, LibraryContent content, RecordStore store, IReadOnlySet<string> downloadedUnits) => section switch
    {
        SidebarSection.Writing => Writing(content, store),
        SidebarSection.Spelling => Spelling(content, store),
        SidebarSection.Recall => [.. content.Catalog.Recall.Select(document => new LibraryRow
        {
            Id = document.Id, Title = document.Title, TitleZh = document.TitleZh ?? "", Part = document.Part ?? 0, Kinds = [document.Subject.Label], Count = document.ItemCount,
        })],
        _ => Exams(section, content, store, downloadedUnits),
    };

    private static List<LibraryRow> Exams(SidebarSection section, LibraryContent content, RecordStore store, IReadOnlySet<string> downloadedUnits)
    {
        // Attempts are sorted newest first; only the latest of each unit counts.
        var latest = new Dictionary<string, Attempt>(StringComparer.Ordinal);
        foreach (var attempt in store.Attempts().Where(attempt => !attempt.IsMock))
        {
            foreach (var id in attempt.UnitIDs) latest.TryAdd(id, attempt);
        }
        var albums = Albums(section.Subject, content.Catalog);
        return [.. content.Catalog.Exams.Where(exam => exam.Subject == section.Subject).Select(exam =>
        {
            var attempt = latest.GetValueOrDefault(exam.Id);
            return new LibraryRow
            {
                Id = exam.Id,
                Title = exam.Title,
                TitleZh = exam.TitleZh ?? "",
                Part = exam.Part,
                Kinds = [.. exam.Kinds.Select(kind => kind.Label)],
                Count = exam.QuestionCount,
                Accuracy = exam.AverageAccuracy,
                Status = attempt is null ? RowStatus.New : attempt.IsSubmitted ? RowStatus.Done : RowStatus.InProgress,
                Result = attempt is { IsSubmitted: true } ? $"{attempt.Correct}/{attempt.Total}" : "",
                IsDownloaded = downloadedUnits.Contains(exam.Id),
                Albums = Of(exam.Id, albums),
            };
        })];
    }

    private static List<LibraryRow> Writing(LibraryContent content, RecordStore store)
    {
        var status = new Dictionary<string, RowStatus>(StringComparer.Ordinal);
        foreach (var essay in store.Essays().Where(essay => !essay.IsMock))
        {
            // An open draft counts more than finished versions.
            if (!essay.IsSubmitted) status[essay.UnitID] = RowStatus.InProgress;
            else status.TryAdd(essay.UnitID, RowStatus.Done);
        }
        var albums = Albums(Subject.Writing, content.Catalog);
        return [.. content.Catalog.Writing.Select(task => new LibraryRow
        {
            Id = task.Id, Title = task.Title, TitleZh = task.TitleZh ?? "", Part = task.Task, Kinds = [task.Category.Label], Count = 1, Status = status.GetValueOrDefault(task.Id), Albums = Of(task.Id, albums),
        })];
    }

    private static List<LibraryRow> Spelling(LibraryContent content, RecordStore store)
    {
        var records = store.Spelling().ToLookup(record => record.UnitID, StringComparer.Ordinal);
        return [.. content.Catalog.Spelling.Select(set =>
        {
            var hasRecords = records.Contains(set.Id);
            var mastered = records[set.Id].Count(record => record.IsMastered);
            return new LibraryRow
            {
                Id = set.Id,
                Title = set.Title,
                TitleZh = set.TitleZh ?? "",
                Part = set.Part ?? 0,
                Kinds = [set.Subject.Label],
                Count = set.ItemCount,
                Status = !hasRecords ? RowStatus.New : mastered >= set.ItemCount ? RowStatus.Done : RowStatus.InProgress,
                Result = hasRecords ? $"{mastered}/{set.ItemCount}" : "",
            };
        })];
    }

    private static ILookup<string, string> Albums(Subject subject, Catalog catalog) =>
        catalog.Albums.Where(album => album.Subject == subject).SelectMany(album => album.UnitIDs.Select(unit => (unit, album.Id))).ToLookup(item => item.unit, item => item.Id, StringComparer.Ordinal);

    private static HashSet<string> Of(string unitID, ILookup<string, string> albums) => albums[unitID].ToHashSet(StringComparer.Ordinal);
}
