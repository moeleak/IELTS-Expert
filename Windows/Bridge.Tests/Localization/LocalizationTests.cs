using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IELTSExpert.Core.Tests;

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
        Assert.AreEqual("Unknown 5", L.T("Unknown %lld", 5));
    }

    /// <summary>The library doesn't contain the texts that only this app has.</summary>
    [TestMethod]
    public void TextsOfThisAppAreAdded()
    {
        L.Language = L.Chinese;
        Assert.AreEqual("使用 Windows 标准控件，跟随系统的浅色或深色模式。", ExamAppearance.Native.Summary);
        Assert.AreEqual("听力", Subject.Listening.Label());
    }

    [TestMethod]
    public void ArgumentsMayHaveEveryType()
    {
        string? nothing = null;
        L.Language = L.Chinese;
        Assert.AreEqual("你的答案：“100%”", L.T("Your answer: %@", "“100%”"));
        Assert.AreEqual("你的答案：", L.T("Your answer: %@", nothing));
        Assert.AreEqual("你的答案：7", L.T("Your answer: %@", 7));
        // Half of an emoji.
        Assert.AreEqual("你的答案：\uFFFD", L.T("Your answer: %@", "\ud83d"));
    }

    /// <summary>Every system counts in its own way.</summary>
    [TestMethod]
    public void DownloadsShowBothSizes() => Assert.AreEqual(OperatingSystem.IsWindows() ? "1.5 KB / 3.22 GB" : "2 kB / 3.46 GB", new DownloadProgress(1536, 3_457_052_506).Amount);

    [TestMethod]
    public void DatesFollowTheLanguage()
    {
        var date = new DateTime(2026, 12, 3, 7, 5, 0, DateTimeKind.Local).ToUniversalTime();
        Assert.StartsWith("12/3/2026 7:05", Dates.ShortDate(date));
        Assert.StartsWith("Thursday, December 3, 2026", Dates.LongDate(date));
        L.Language = L.Chinese;
        Assert.StartsWith("2026/12/3 ", Dates.ShortDate(date));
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
        var translations = new Dictionary<string, JsonNode>();
        foreach (var file in new[] { "Shared/Strings/Localizable.xcstrings", "Windows/Bridge/Resources/Windows.xcstrings" })
        {
            var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(TestPaths.Repository, file)))!;
            foreach (var (key, text) in catalog["strings"]!.AsObject())
            {
                if (text?["localizations"]?[L.Chinese] is { } translation) translations[key] = translation;
            }
        }
        var problems = new List<string>();
        foreach (var folder in new[] { "App", "Bridge" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(TestPaths.Repository, "Windows", folder), "*", SearchOption.AllDirectories))
            {
                if (Path.GetExtension(file) is not (".cs" or ".xaml")) continue;
                foreach (Match match in TextInCode().Matches(File.ReadAllText(file)))
                {
                    // "///" lines show examples.
                    if (match.Groups["comment"].Success) continue;
                    var key = match.Groups["key"].Value.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\n", "\n", StringComparison.Ordinal);
                    if (!translations.TryGetValue(key, out var translation)) problems.Add($"{Path.GetFileName(file)}: no translation of “{key}”");
                    else if (!Texts(translation).All(text => Placeholders(text).SequenceEqual(Placeholders(key)))) problems.Add($"{Path.GetFileName(file)}: other placeholders in the translation of “{key}”");
                }
            }
        }
        Assert.IsEmpty(problems, string.Join("\n", problems));
    }

    /// <summary>A text may have a variant for the singular.</summary>
    private static IEnumerable<string> Texts(JsonNode? translation) => translation switch
    {
        JsonObject parts when parts["stringUnit"]?["value"] is { } value => [value.GetValue<string>()],
        JsonObject parts => parts.SelectMany(part => Texts(part.Value)),
        _ => [],
    };

    private static IEnumerable<string> Placeholders(string text) => PlaceholderPattern().Matches(text).Select(match => match.Value);

    [GeneratedRegex(@"(?<comment>///[^\n]*)?(?:\bL\.T\(\s*""(?<key>(?:[^""\\]|\\.)*)""|\{\w+:Localized Text='(?<key>[^']*)'\})")]
    private static partial Regex TextInCode();

    [GeneratedRegex("%lld|%@")]
    private static partial Regex PlaceholderPattern();
}
