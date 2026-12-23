using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Practice;

/// <summary>Assembles a paper with the structure of the real exam.</summary>
public static class MockPaper
{
    /// <summary>Reading and writing take 60 minutes each; listening depends on the audio, plus 2 minutes to check answers.</summary>
    public const int Minutes = 60;
    public const double ListeningReview = 120;

    /// <summary>How many parts, passages or tasks a paper has.</summary>
    public static int PartCount(Subject subject) => subject switch
    {
        Subject.Listening => 4,
        Subject.Reading => 3,
        _ => 2,
    };

    /// <summary>The units that fit a part of the paper.</summary>
    public static IReadOnlyList<(string Id, string Title, string? TitleZh)> Choices(Subject subject, int part, Catalog catalog) => subject == Subject.Writing
        ? [.. catalog.Writing.Where(task => task.Task == part).Select(task => (task.Id, task.Title, task.TitleZh))]
        : [.. catalog.Exams.Where(exam => exam.Subject == subject && exam.Part == part).Select(exam => (exam.Id, exam.Title, exam.TitleZh))];

    /// <summary>Draws one unit at random for each part, preferring ones that haven't been done. Null when the pack has no unit for a part.</summary>
    public static IReadOnlyList<string>? Draw(Subject subject, Catalog catalog, IReadOnlySet<string> attempted, Random random)
    {
        var chosen = new List<string>();
        for (var part = 1; part <= PartCount(subject); part++)
        {
            var all = Choices(subject, part, catalog).Select(choice => choice.Id).ToList();
            var fresh = all.Where(id => !attempted.Contains(id)).ToList();
            var candidates = fresh.Count > 0 ? fresh : all;
            if (candidates.Count == 0) return null;
            chosen.Add(candidates[random.Next(candidates.Count)]);
        }
        return chosen;
    }
}
