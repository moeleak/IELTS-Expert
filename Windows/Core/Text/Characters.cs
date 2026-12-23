using System.Globalization;
using System.Text;

namespace IELTSExpert.Core.Text;

/// <summary>The character classes of Swift, which decide how words are counted and compared.</summary>
public static class Characters
{
    /// <summary>Letters, including those that count as numbers in some languages.</summary>
    public static bool IsLetter(Rune rune) => Rune.IsLetter(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherNumber && Rune.GetNumericValue(rune) < 0;

    /// <summary>Digits of all scripts and signs such as ½.</summary>
    public static bool IsNumber(Rune rune) => Rune.IsNumber(rune) || Rune.GetNumericValue(rune) >= 0;

    /// <summary>The pieces between spaces, tabs and line ends.</summary>
    public static IEnumerable<string> Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
