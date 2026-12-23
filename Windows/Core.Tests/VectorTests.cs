using System.Text.Json;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Text;
using IELTSExpert.Core.Update;

namespace IELTSExpert.Core.Tests;

/// <summary>Compares this library with the one of the Mac app, whose tests write the expected results into Pack/Tests/Vectors.</summary>
[TestClass]
public class VectorTests
{
    private static void Check(string name, Func<JsonElement, (object? Actual, object? Expected)> compare)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TestPaths.Repository, "Pack", "Tests", "Vectors", $"{name}.json")));
        var problems = new List<string>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var (actual, expected) = compare(item);
            if (!Equals(actual, expected)) problems.Add($"{item.GetRawText()[..Math.Min(200, item.GetRawText().Length)]}: {actual}");
        }
        Assert.IsGreaterThan(0, document.RootElement.GetArrayLength());
        Assert.IsEmpty(problems, string.Join("\n", problems));
    }

    private static string Text(JsonElement item, string name) => item.GetProperty(name).GetString()!;

    [TestMethod]
    public void Answers() => Check("answers", item => (
        (AnswerMatcher.Normalize(Text(item, "response")), AnswerMatcher.Matches(Text(item, "response"), [.. item.GetProperty("accepted").EnumerateArray().Select(answer => answer.GetString()!)])),
        (Text(item, "normalized"), item.GetProperty("isCorrect").GetBoolean())));

    [TestMethod]
    public void Bands() => Check("bands", item =>
    {
        var subject = Enum.Parse<Subject>(Text(item, "subject"), ignoreCase: true);
        var total = item.GetProperty("total").GetInt32();
        return (
            string.Join(' ', Enumerable.Range(0, total + 1).Select(correct => BandScale.Estimate(subject, correct, total) ?? -1)),
            string.Join(' ', item.GetProperty("bands").EnumerateArray().Select(band => band.GetDouble())));
    });

    [TestMethod]
    public void Words() => Check("words", item => (WordCounter.Count(Text(item, "text")), item.GetProperty("count").GetInt32()));

    [TestMethod]
    public void Dictations() => Check("dictation", item =>
    {
        var result = Dictation.Compare(Text(item, "input"), Text(item, "reference"));
        // Without the extra words it is the sentence, and without the missed ones it is what was typed.
        Assert.AreEqual(Letters(Text(item, "reference")), Letters(string.Join(' ', result.Where(word => word.State != DictationState.Extra).Select(word => word.Text))));
        Assert.AreEqual(Letters(Text(item, "input")), Letters(string.Join(' ', result.Where(word => word.State != DictationState.Missed).Select(word => word.Text))));
        return (
            (result.Count(word => word.State == DictationState.Missed), result.Count(word => word.State == DictationState.Extra)),
            (item.GetProperty("missed").GetInt32(), item.GetProperty("extra").GetInt32()));
    });

    private static string Letters(string text) => string.Concat(text.Normalize().ToUpperInvariant().Where(char.IsLetterOrDigit));

    [TestMethod]
    public void Versions() => Check("versions", item =>
    {
        SemanticVersion? first = SemanticVersion.Parse(Text(item, "version")), second = SemanticVersion.Parse(Text(item, "other"));
        return (first is null || second is null ? "" : first.CompareTo(second) switch { < 0 => "<", 0 => "=", _ => ">" }, Text(item, "order"));
    });

    [TestMethod]
    public void ReleaseNotes() => Check("releaseNotes", item => (new AppRelease { Tag = "v1", Notes = Text(item, "body"), IsDraft = false, IsPrerelease = false, Assets = [] }.Changes, Text(item, "changes")));

    [TestMethod]
    public void ReadingOrders() => Check("readingOrder", item =>
    {
        static IEnumerable<(string, int)> Positions(JsonElement list) => list.EnumerateArray().Select(position => (Text(position, "anchor"), position.GetProperty("location").GetInt32()));
        var unit = item.TryGetProperty("unit", out var json) ? CoreJson.Read<ExamUnit>(JsonSerializer.SerializeToUtf8Bytes(json)) ?? throw new JsonException("not a unit") : null;
        return (string.Join(' ', Positions(item.GetProperty("positions")).Order(new ReadingOrder(unit))), string.Join(' ', Positions(item.GetProperty("sorted"))));
    });
}
