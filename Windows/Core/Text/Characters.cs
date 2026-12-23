using System.Text;

namespace IELTSExpert.Core.Text;

/// <summary>The character classes that decide how words are counted and compared.</summary>
internal static class Characters
{
    /// <summary>Letters and numbers of all scripts, including signs such as ½.</summary>
    public static bool IsLetterOrNumber(Rune rune) => Rune.IsLetter(rune) || Rune.IsNumber(rune);

    /// <summary>The pieces between spaces, tabs and line ends.</summary>
    public static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
