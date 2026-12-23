using System.Text.Json.Serialization;

namespace IELTSExpert.Core.Model;

[JsonConverter(typeof(CamelCaseEnumConverter<WritingCategory>))]
public enum WritingCategory
{
    DataChart,
    Map,
    Process,
    Diagram,
    Opinion,
    Discussion,
    Report,
    Mixed,
    Comparison,
    AdvantageDisadvantage,
}

public sealed record WritingTask
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? TitleZh { get; init; }

    /// <summary>Task 1 or Task 2.</summary>
    public required int Task { get; init; }
    public required WritingCategory Category { get; init; }
    public string? Topic { get; init; }
    public required IReadOnlyList<string> Prompt { get; init; }
    public string? Image { get; init; }

    [JsonIgnore]
    public int Minutes => Task == 1 ? 20 : 40;

    [JsonIgnore]
    public int MinimumWords => Task == 1 ? 150 : 250;
}

public sealed record SpellingSet
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? TitleZh { get; init; }
    public int? Part { get; init; }
    public required IReadOnlyList<SpellingItem> Items { get; init; }
}

public sealed record SpellingItem
{
    public required string Id { get; init; }
    public required int Number { get; init; }
    public required string Prefix { get; init; }
    public required string Suffix { get; init; }
    public required IReadOnlyList<string> Answers { get; init; }
    public string? Meaning { get; init; }
    public string? Translation { get; init; }
    public string? WordAudio { get; init; }
    public string? SentenceAudio { get; init; }
}

/// <summary>A recall document with only the answer sentences or a summary.</summary>
public sealed record RecallDocument
{
    public required string Id { get; init; }
    public required Subject Subject { get; init; }
    public required string Title { get; init; }
    public string? TitleZh { get; init; }
    public int? Part { get; init; }
    public required IReadOnlyList<RecallSection> Sections { get; init; }
}

public sealed record RecallSection
{
    public string? Title { get; init; }
    public required IReadOnlyList<RecallEntry> Entries { get; init; }
}

/// <summary>English and its translation; only one of them when the source has no counterpart.</summary>
public sealed record RecallEntry
{
    public string? English { get; init; }
    public string? Chinese { get; init; }
}
