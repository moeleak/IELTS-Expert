using System.Text.RegularExpressions;

namespace IELTSExpert.Core.Update;

/// <summary>Release notes are written in Markdown, of which only the text is shown.</summary>
public static partial class ReleaseNotes
{
    /// <summary>The text without the signs for bold text, code and links. List items get a bullet.</summary>
    public static string Plain(string markdown)
    {
        var text = Link().Replace(markdown, "$1");
        text = Marks().Replace(text, "$2");
        text = Heading().Replace(text, "");
        return Item().Replace(text, "$1• ");
    }

    [GeneratedRegex(@"!?\[([^\]\n]*)\]\([^)\s]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"(\*\*|__|`)(?=\S)([^\n]+?)(?<=\S)\1", RegexOptions.CultureInvariant)]
    private static partial Regex Marks();

    [GeneratedRegex(@"^#{1,6} +", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^( *)[-*+] +", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Item();
}
