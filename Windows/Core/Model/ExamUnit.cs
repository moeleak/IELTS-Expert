using System.Text.Json.Serialization;

namespace IELTSExpert.Core.Model;

/// <summary>A listening or reading unit, equal to one part or passage of the real exam.</summary>
public sealed record ExamUnit
{
    public required string Id { get; init; }
    public required Subject Subject { get; init; }
    public required string Title { get; init; }
    public string? TitleZh { get; init; }
    public required int Part { get; init; }
    public required IReadOnlyList<Inline> Instructions { get; init; }

    /// <summary>Reading only. Listening transcripts are in transcripts/.</summary>
    public Passage? Passage { get; init; }

    /// <summary>Listening only; a path inside the pack.</summary>
    public string? Audio { get; init; }
    public required IReadOnlyList<QuestionGroup> Groups { get; init; }

    [JsonIgnore]
    public IEnumerable<Question> Questions => Groups.SelectMany(group => group.Questions);
}

public sealed record Passage
{
    public required string Title { get; init; }
    public required IReadOnlyList<PassageParagraph> Paragraphs { get; init; }
}

[JsonConverter(typeof(CamelCaseEnumConverter<ParagraphRole>))]
public enum ParagraphRole
{
    Body,

    /// <summary>An introduction, subheading or footnote, without sentence indexes.</summary>
    Note,
}

public sealed record PassageParagraph
{
    public required ParagraphRole Role { get; init; }

    /// <summary>The letter of the paragraph, such as "A".</summary>
    public string? Label { get; init; }
    public required IReadOnlyList<PassageSentence> Sentences { get; init; }
}

public sealed record PassageSentence
{
    /// <summary>Used by explanations to find the text; null in paragraphs that were added back.</summary>
    public int? Index { get; init; }
    public required string Text { get; init; }
}

public sealed record QuestionGroup
{
    public required string Id { get; init; }
    public required string Range { get; init; }
    public required IReadOnlyList<Inline> Instructions { get; init; }
    public string? Title { get; init; }
    public string? Subtitle { get; init; }
    public required QuestionBody Body { get; init; }
    public required IReadOnlyList<Question> Questions { get; init; }

    [JsonIgnore]
    public QuestionKind Kind => Body switch
    {
        QuestionBody.SingleChoice { Judgement: true } => QuestionKind.Judgement,
        QuestionBody.SingleChoice => QuestionKind.SingleChoice,
        QuestionBody.MultiChoice => QuestionKind.MultiChoice,
        QuestionBody.Matching { Content.Headings: true } => QuestionKind.Headings,
        QuestionBody.Matching => QuestionKind.Matching,
        QuestionBody.Labelling { Image: null } => QuestionKind.ParagraphLocating,
        QuestionBody.Labelling => QuestionKind.Labelling,
        _ => QuestionKind.Completion,
    };

    [JsonIgnore]
    public string? Image => Body switch
    {
        QuestionBody.Completion completion => completion.Image,
        QuestionBody.Labelling labelling => labelling.Image,
        QuestionBody.Matching matching => matching.Content.Image,
        _ => null,
    };
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Completion), "completion")]
[JsonDerivedType(typeof(SingleChoice), "singleChoice")]
[JsonDerivedType(typeof(MultiChoice), "multiChoice")]
[JsonDerivedType(typeof(Matching), "matching")]
[JsonDerivedType(typeof(Labelling), "labelling")]
public abstract record QuestionBody
{
    private QuestionBody() { }

    public sealed record Completion : QuestionBody
    {
        public required IReadOnlyList<Block> Content { get; init; }
        public string? Image { get; init; }
    }

    /// <summary>The options are in <see cref="Question.Options"/>. <see cref="Judgement"/> covers TRUE / FALSE / NOT GIVEN and similar.</summary>
    public sealed record SingleChoice : QuestionBody
    {
        public bool Judgement { get; init; }
    }

    public sealed record MultiChoice : QuestionBody
    {
        public required IReadOnlyList<Inline> Stem { get; init; }
        public required IReadOnlyList<Option> Options { get; init; }
    }

    public sealed record Matching : QuestionBody
    {
        [JsonPropertyName("matching")]
        public required MatchingContent Content { get; init; }
    }

    /// <summary>A map question with an image; without one, "which paragraph contains the following information".</summary>
    public sealed record Labelling : QuestionBody
    {
        public string? Image { get; init; }
        public required IReadOnlyList<Option> Options { get; init; }
    }
}

public sealed record MatchingContent
{
    public required IReadOnlyList<Block> Content { get; init; }
    public required IReadOnlyList<Option> Options { get; init; }
    public required bool Reusable { get; init; }

    /// <summary>Matching headings; the gaps are shown above the paragraphs.</summary>
    public required bool Headings { get; init; }
    public string? Image { get; init; }
}

public sealed record Option
{
    public required string Label { get; init; }
    public required string Text { get; init; }
}

public sealed record Question
{
    public required string Id { get; init; }
    public required int Number { get; init; }
    public required IReadOnlyList<Inline> Prompt { get; init; }

    /// <summary>Single choice only; other kinds share the options of the group.</summary>
    public required IReadOnlyList<Option> Options { get; init; }

    /// <summary>Any match is correct. For choices, these are option labels.</summary>
    public required IReadOnlyList<string> Answers { get; init; }
    public required IReadOnlyList<Explanation> Explanations { get; init; }

    /// <summary>The first and last index of the sentences with the answer, inclusive.</summary>
    public IReadOnlyList<int>? Evidence { get; init; }

    /// <summary>For heading questions, the index into the paragraphs of the passage.</summary>
    public int? Paragraph { get; init; }

    [JsonIgnore]
    public (int First, int Last)? EvidenceRange => Evidence is [var first, ..] && first <= Evidence[^1] ? (first, Evidence[^1]) : null;
}

[JsonConverter(typeof(CamelCaseEnumConverter<ExplanationKind>))]
public enum ExplanationKind
{
    Analysis,
    Quote,
    Trap,
}

public sealed record Explanation
{
    public required ExplanationKind Kind { get; init; }
    public required string Text { get; init; }
}
