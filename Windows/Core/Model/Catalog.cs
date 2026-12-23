using System.Text.Json.Serialization;

namespace IELTSExpert.Core.Model;

public sealed record PackManifest
{
    public const int CurrentSchema = 1;

    /// <summary>Stays the same when the pack is rebuilt; records are linked by it.</summary>
    public required string PackID { get; init; }
    public required string ContentVersion { get; init; }
    public required int SchemaVersion { get; init; }
    public required string Title { get; init; }
    public required string CreatedAt { get; init; }
    public required PackCounts Counts { get; init; }
}

public sealed record PackCounts
{
    public required int Listening { get; init; }
    public required int Reading { get; init; }
    public required int Writing { get; init; }
    public required int Spelling { get; init; }
    public required int Recall { get; init; }
    public required int Questions { get; init; }
    public required int Media { get; init; }
}

[JsonConverter(typeof(CamelCaseEnumConverter<Subject>))]
public enum Subject
{
    Listening,
    Reading,
    Writing,
}

[JsonConverter(typeof(CamelCaseEnumConverter<QuestionKind>))]
public enum QuestionKind
{
    Completion,
    SingleChoice,
    Judgement,
    MultiChoice,
    Matching,
    Headings,
    Labelling,
    ParagraphLocating,
}

/// <summary>The catalog read at launch, with only the summaries that lists need.</summary>
public sealed record Catalog
{
    public required IReadOnlyList<Album> Albums { get; init; }
    public required IReadOnlyList<ExamSummary> Exams { get; init; }
    public required IReadOnlyList<WritingSummary> Writing { get; init; }
    public required IReadOnlyList<DrillSummary> Spelling { get; init; }
    public required IReadOnlyList<DrillSummary> Recall { get; init; }

    /// <summary>The opening and closing audio of a listening mock exam.</summary>
    public string? IntroAudio { get; init; }
    public string? OutroAudio { get; init; }
}

public sealed record Album
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required Subject Subject { get; init; }
    public required IReadOnlyList<string> UnitIDs { get; init; }
}

public sealed record ExamSummary
{
    public required string Id { get; init; }
    public required Subject Subject { get; init; }
    public required string Title { get; init; }
    public string? TitleZh { get; init; }
    public required int Part { get; init; }
    public required int QuestionCount { get; init; }
    public required IReadOnlyList<QuestionKind> Kinds { get; init; }

    /// <summary>The average accuracy given by the original data, 0–100.</summary>
    public double? AverageAccuracy { get; init; }

    /// <summary>The media paths this unit needs, which are downloaded in advance when the pack is online.</summary>
    public required IReadOnlyList<string> Media { get; init; }
}

public sealed record WritingSummary
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? TitleZh { get; init; }
    public required int Task { get; init; }
    public required WritingCategory Category { get; init; }
    public string? Topic { get; init; }
}

/// <summary>The summary shared by spelling and recall lists.</summary>
public sealed record DrillSummary
{
    public required string Id { get; init; }
    public required Subject Subject { get; init; }
    public required string Title { get; init; }
    public string? TitleZh { get; init; }
    public int? Part { get; init; }
    public required int ItemCount { get; init; }
}
