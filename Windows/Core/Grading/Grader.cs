using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Grading;

/// <param name="Results">Question number → whether it is correct. Unanswered questions are false.</param>
public sealed record UnitGrade(IReadOnlyDictionary<int, bool> Results)
{
    public int Correct => Results.Values.Count(result => result);
    public int Total => Results.Count;
}

public static class Grader
{
    /// <param name="responses">Keyed by question number. Each number of a multiple-choice question holds one chosen label, in any order.</param>
    public static UnitGrade Grade(IEnumerable<QuestionGroup> groups, IReadOnlyDictionary<int, string> responses)
    {
        var results = new SortedDictionary<int, bool>();
        foreach (var group in groups)
        {
            if (group.Body is QuestionBody.MultiChoice)
            {
                var chosen = group.Questions.Select(question => responses.GetValueOrDefault(question.Number)).OfType<string>().Select(AnswerMatcher.Normalize).ToHashSet(StringComparer.Ordinal);
                foreach (var question in group.Questions) results[question.Number] = question.Answers.Any(answer => chosen.Contains(AnswerMatcher.Normalize(answer)));
            }
            else
            {
                foreach (var question in group.Questions) results[question.Number] = AnswerMatcher.Matches(responses.GetValueOrDefault(question.Number) ?? "", question.Answers);
            }
        }
        return new UnitGrade(results);
    }
}

/// <summary>Estimates the band from a raw score out of 40. The real conversion varies slightly between tests, so this is for reference only.</summary>
public static class BandScale
{
    private static readonly (int Correct, double Band)[] Listening =
        [(39, 9), (37, 8.5), (35, 8), (32, 7.5), (30, 7), (26, 6.5), (23, 6), (18, 5.5), (16, 5), (13, 4.5), (11, 4), (8, 3.5), (6, 3), (4, 2.5)];

    private static readonly (int Correct, double Band)[] AcademicReading =
        [(39, 9), (37, 8.5), (35, 8), (33, 7.5), (30, 7), (27, 6.5), (23, 6), (19, 5.5), (15, 5), (13, 4.5), (10, 4), (8, 3.5), (6, 3), (4, 2.5)];

    /// <summary>Only complete sets of 40 questions get an estimate.</summary>
    public static double? Estimate(Subject subject, int correct, int total)
    {
        if (total != 40 || correct is < 0 or > 40 || subject == Subject.Writing) return null;
        foreach (var (minimum, band) in subject == Subject.Listening ? Listening : AcademicReading)
        {
            if (correct >= minimum) return band;
        }
        return correct > 0 ? 2 : 0;
    }
}
