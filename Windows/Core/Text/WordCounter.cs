namespace IELTSExpert.Core.Text;

public static class WordCounter
{
    /// <summary>A word is a run between spaces with at least one letter or digit, which is how the exam counts.</summary>
    public static int Count(string text) => Characters.Words(text).Count(word => word.EnumerateRunes().Any(Characters.IsLetterOrNumber));
}
