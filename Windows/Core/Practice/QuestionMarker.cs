using System.Globalization;
using System.Text.RegularExpressions;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Practice;

/// <summary>A cell of the exam-style navigation. The numbers of a multiple-choice question share one cell, such as "18–19".</summary>
public sealed record QuestionMarker(IReadOnlyList<int> Numbers)
{
    public int Id => Numbers[0];
    public string Label => Numbers.Count == 1 ? $"{Numbers[0]}" : $"{Numbers[0]}–{Numbers[^1]}";
}

public static partial class ExamLayout
{
    public static IEnumerable<QuestionMarker> Markers(this ExamUnit unit) => unit.Groups.SelectMany(Markers);

    public static IEnumerable<QuestionMarker> Markers(this QuestionGroup group)
    {
        if (group.Body is QuestionBody.MultiChoice) return group.Questions.Count == 0 ? [] : [new QuestionMarker([.. group.Questions.Select(question => question.Number)])];
        return group.Questions.Select(question => new QuestionMarker([question.Number]));
    }

    /// <summary>The number under which a question is found on the page: the numbers of a multiple-choice question share one place.</summary>
    public static int? PlaceOf(this ExamUnit unit, int number) => unit.Markers().FirstOrDefault(marker => marker.Numbers.Contains(number))?.Id;

    /// <summary>The label and text of an option. The label is shown only once when it is all there is.</summary>
    public static string FullTitle(this Option option) => option.ExamTitle(showsLetter: true);

    /// <summary>The exam usually shows only the text of an option.</summary>
    public static string ExamTitle(this Option option, bool showsLetter)
    {
        if (option.Text.Length == 0 || option.Text == option.Label) return option.Label;
        return showsLetter ? $"{option.Label}  {option.Text}" : option.Text;
    }

    /// <summary>The exam doesn't show option letters unless the question asks for a letter.</summary>
    public static bool ShowsOptionLetters(this QuestionGroup group)
    {
        var text = string.Concat(group.Instructions.OfType<Inline.Text>().Select(inline => inline.Value));
        if (text.Contains("letter", StringComparison.OrdinalIgnoreCase)) return true;
        // "the correct person, A–D". In heading questions, "paragraphs, A–G" refers to the paragraphs instead.
        return group.Kind != QuestionKind.Headings && LetterRange().IsMatch(text);
    }

    [GeneratedRegex(@"\b[A-Z]\s?[–-]\s?[A-Z]\b", RegexOptions.CultureInvariant)]
    private static partial Regex LetterRange();
}

/// <summary>The time shown in the exam header, to the minute. It is English in every language, like the exam.</summary>
public static class ExamClock
{
    public static string Text(double? remaining, double elapsed) => remaining switch
    {
        null => Minutes((int)(elapsed / 60)) + " elapsed",
        <= 0 => "Time is up",
        { } seconds => Minutes((int)Math.Ceiling(seconds / 60)) + " remaining",
    };

    /// <summary>Alerts for ten seconds when 10 and 5 minutes remain.</summary>
    public static bool IsAlerting(double? remaining) => remaining is (>= 590 and <= 600) or (>= 290 and <= 300);

    private static string Minutes(int count) => count == 1 ? "1 minute" : string.Create(CultureInfo.InvariantCulture, $"{count} minutes");
}

public static class Clock
{
    /// <summary>Such as "9:05" or "1:02:30".</summary>
    public static string Text(double seconds)
    {
        var whole = (long)Math.Floor(Math.Max(0, seconds));
        return whole >= 3600
            ? string.Create(CultureInfo.InvariantCulture, $"{whole / 3600}:{whole / 60 % 60:00}:{whole % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{whole / 60}:{whole % 60:00}");
    }
}
