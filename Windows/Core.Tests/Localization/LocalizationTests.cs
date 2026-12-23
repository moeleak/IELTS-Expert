using System.Text.RegularExpressions;
using IELTSExpert.Core.Localization;

namespace IELTSExpert.Core.Tests.Localization;

/// <summary>These tests change the language of the whole process, so they must not run next to others that read it.</summary>
[TestClass]
[DoNotParallelize]
public partial class LocalizationTests
{
    [TestCleanup]
    public void Reset() => L.Language = L.English;

    [TestMethod]
    public void TextsAreTranslatedWithTheirArguments()
    {
        Assert.AreEqual("1 question", L.T("%lld questions", 1));
        Assert.AreEqual("12 questions", L.T("%lld questions", 12));
        Assert.AreEqual("1,234 questions", L.T("%lld questions", 1234L));
        Assert.AreEqual("Wrong once", L.T("Wrong %lld times", 1));
        L.Language = L.Chinese;
        Assert.AreEqual("1 题", L.T("%lld questions", 1));
        Assert.AreEqual("1,234 题", L.T("%lld questions", 1234));
        Assert.AreEqual("高亮", L.T("Highlight"));
        Assert.AreEqual("题库包已损坏：文件头中的位置无效", L.Error("The question pack is damaged: %@", L.Error("an offset in the header is invalid")));
        Assert.AreEqual("Unknown 5", L.T("Unknown %lld", 5));
    }

    [TestMethod]
    public void ListsFollowTheLanguage()
    {
        Assert.AreEqual("A, B, C", L.List(["A", "B", "C"]));
        Assert.AreEqual("A", L.List(["A"]));
        L.Language = L.Chinese;
        Assert.AreEqual("A、B、C", L.List(["A", "B", "C"]));
    }

    [TestMethod]
    public void LanguageFollowsWindows()
    {
        Assert.AreEqual(L.Chinese, L.ClosestLanguage(["zh-CN", "en-US"]));
        Assert.AreEqual(L.English, L.ClosestLanguage(["de-DE", "en-GB", "zh-TW"]));
        Assert.AreEqual(L.English, L.ClosestLanguage([]));
    }

    /// <summary>Every text in the code needs a Chinese translation with the same placeholders.</summary>
    [TestMethod]
    public void EveryTextInTheCodeIsTranslated()
    {
        StringCatalog[] app = [StringCatalog.Load("Localizable.xcstrings"), StringCatalog.Load("Windows.xcstrings")], errors = [StringCatalog.Load("PackError.xcstrings"), StringCatalog.Load("Windows.xcstrings")];
        var problems = new List<string>();
        foreach (var folder in new[] { "App", "Core" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(TestPaths.Repository, "Windows", folder), "*", SearchOption.AllDirectories))
            {
                if (Path.GetExtension(file) is not (".cs" or ".xaml")) continue;
                foreach (Match match in TextInCode().Matches(File.ReadAllText(file)))
                {
                    // "///" lines show examples.
                    if (match.Groups["comment"].Success) continue;
                    var key = match.Groups["key"].Value.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\n", "\n", StringComparison.Ordinal);
                    var catalogs = match.Groups["kind"].Value is "Error" or "Corrupted" or "Network" ? errors : app;
                    var catalog = catalogs.FirstOrDefault(catalog => catalog.Has(key, L.Chinese));
                    if (catalog is null) problems.Add($"{Path.GetFileName(file)}: no translation of “{key}”");
                    else if (!Placeholders(key).SequenceEqual(Placeholders(catalog.Find(key, L.Chinese, [])!))) problems.Add($"{Path.GetFileName(file)}: other placeholders in the translation of “{key}”");
                }
            }
        }
        Assert.IsEmpty(problems, string.Join("\n", problems));
    }

    private static IEnumerable<string> Placeholders(string text) => PlaceholderPattern().Matches(text).Select(match => match.Value);

    [GeneratedRegex(@"(?<comment>///[^\n]*)?(?:\b(?:L\.(?<kind>T|Error)|PackException\.(?<kind>Corrupted|Network))\(\s*""(?<key>(?:[^""\\]|\\.)*)""|\{\w+:Localized Text='(?<key>[^']*)'\})")]
    private static partial Regex TextInCode();

    [GeneratedRegex("%lld|%@")]
    private static partial Regex PlaceholderPattern();
}
