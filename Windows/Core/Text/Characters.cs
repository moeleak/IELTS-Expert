using System.Text;

namespace IELTSExpert.Core.Text;

/// <summary>The character classes that decide how words are counted and compared.</summary>
internal static class Characters
{
    /// <summary>Letters and numbers of all scripts, including signs such as ½.</summary>
    public static bool IsLetterOrNumber(Rune rune) => Rune.IsLetter(rune) || Rune.IsNumber(rune);

    /// <summary>One form for characters that can be written in several ways, such as é. Half of an emoji, which some programs leave behind when they cut a text, is replaced.</summary>
    public static string Composed(string text) => string.Concat(text.EnumerateRunes()).Normalize(NormalizationForm.FormC);

    /// <summary>The pieces between spaces, tabs and line ends.</summary>
    public static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
