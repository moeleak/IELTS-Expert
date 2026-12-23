using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Storage;

/// <summary>A listening or reading attempt, either a single unit or a whole mock exam.</summary>
public sealed record Attempt
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string PackID { get; init; }
    public required Subject Subject { get; init; }
    public required bool IsMock { get; init; }
    public required string Title { get; init; }
    public required IReadOnlyList<string> UnitIDs { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }

    /// <summary>Null while the attempt can be continued.</summary>
    public DateTimeOffset? SubmittedAt { get; init; }

    /// <summary>In seconds.</summary>
    public double Elapsed { get; init; }

    /// <summary>Question number → answer.</summary>
    public IReadOnlyDictionary<int, string> Responses { get; init; } = new Dictionary<int, string>();
    public IReadOnlyList<int> Flagged { get; init; } = [];
    public int Correct { get; init; }
    public required int Total { get; init; }

    public bool IsSubmitted => SubmittedAt is not null;
    public double? Band => IsSubmitted ? BandScale.Estimate(Subject, Correct, Total) : null;
}

/// <summary>A mistake. Answering correctly later marks it as mastered; the record is kept.</summary>
public sealed record Mistake
{
    public required long Id { get; init; }
    public required string UnitID { get; init; }
    public required int Number { get; init; }
    public required Subject Subject { get; init; }
    public required int WrongCount { get; init; }
    public required DateTimeOffset LastWrongAt { get; init; }
    public DateTimeOffset? MasteredAt { get; init; }
    public required string LastResponse { get; init; }

    public bool IsMastered => MasteredAt is not null;
}

/// <summary>A highlight or note; its position is stored as UTF-16 offsets within the text.</summary>
public sealed record Annotation
{
    public required long Id { get; init; }
    public required string UnitID { get; init; }

    /// <summary>Where the text is within the unit.</summary>
    public required string Anchor { get; init; }
    public required TextSpan Range { get; init; }

    /// <summary>Null for a highlight.</summary>
    public string? Note { get; init; }

    /// <summary>The quoted text, shown in the list of notes.</summary>
    public required string Quote { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>An essay. A draft has no <see cref="SubmittedAt"/> and there is at most one per task; the others are previous versions.</summary>
public sealed record Essay
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string PackID { get; init; }
    public required string UnitID { get; init; }
    public string Text { get; init; } = "";
    public required DateTimeOffset StartedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? SubmittedAt { get; init; }

    /// <summary>In seconds.</summary>
    public double Elapsed { get; init; }
    public bool IsMock { get; init; }

    public bool IsSubmitted => SubmittedAt is not null;
}

/// <summary>The result of a single word in the spelling drill.</summary>
public sealed record SpellingRecord(string UnitID, string ItemID, int Attempts, int Mistakes, bool IsMastered);

/// <summary>What has changed, so that a screen reads only what it shows.</summary>
[Flags]
public enum RecordKinds
{
    Attempts = 1,
    Mistakes = 2,
    Annotations = 4,
    Essays = 8,
    Spelling = 16,
}
