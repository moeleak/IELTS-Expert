using System.Text;
using System.Text.RegularExpressions;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Grading;

public static partial class AnswerMatcher
{
    /// <summary>Ignores case, surrounding and repeated spaces, curly quotes, dash variants and thousands separators.</summary>
    public static string Normalize(string answer)
    {
        // Swift treats "é" as one character and as "e" with an accent alike, so choose one form before comparing.
        var text = answer.Normalize(NormalizationForm.FormC).ToLowerInvariant()
            .Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"').Replace('–', '-').Replace('—', '-').Replace('‑', '-');
        text = ThousandsSeparator().Replace(text, "$1");
        return string.Join(' ', Characters.Words(text));
    }

    public static bool Matches(string response, IEnumerable<string> accepted)
    {
        var normalized = Normalize(response);
        return normalized.Length > 0 && accepted.Any(answer => Normalize(answer) == normalized);
    }

    [GeneratedRegex(@"(\d),(?=\d{3}(?!\d))", RegexOptions.CultureInvariant)]
    private static partial Regex ThousandsSeparator();
}
