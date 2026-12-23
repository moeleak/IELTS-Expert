using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Text;

/// <summary>What belongs to which paragraph of a passage.</summary>
public static class PassageLayout
{
    /// <summary>The gap of a heading question, which sits right above its paragraph.</summary>
    public sealed record HeadingGap(Question Question, QuestionGroup Group, MatchingContent Matching);

    public static HeadingGap? HeadingAbove(this ExamUnit unit, int paragraph)
    {
        foreach (var group in unit.Groups)
        {
            if (group.Body is QuestionBody.Matching { Content: { Headings: true } matching } && group.Questions.FirstOrDefault(question => question.Paragraph == paragraph) is { } question) return new HeadingGap(question, group, matching);
        }
        return null;
    }

    /// <summary>All gaps of the group are in the passage, so its questions only show the list of headings.</summary>
    public static bool IsInPassage(this QuestionGroup group) => group.Body is QuestionBody.Matching { Content.Headings: true } && group.Questions.All(question => question.Paragraph is not null);

    /// <summary>The first paragraph with one of the sentences from <paramref name="first"/> to <paramref name="last"/>.</summary>
    public static int? ParagraphOf(this IReadOnlyList<ParagraphContent> paragraphs, int first, int last)
    {
        for (var index = 0; index < paragraphs.Count; index++)
        {
            if (paragraphs[index].Range(first, last) is not null) return index;
        }
        return null;
    }
}
