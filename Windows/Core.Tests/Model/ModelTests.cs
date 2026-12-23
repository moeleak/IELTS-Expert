using System.Text;
using System.Text.Json;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Tests.Model;

[TestClass]
public class ModelTests
{
    /// <summary>A group with everything that needs its own code, as the Swift tool writes it.</summary>
    private const string Group = """
        {"body":{"content":[{"text":{"bullet":"•","centered":true,"indent":2,"inlines":[{"style":3,"text":"a"},{"break":true},{"blank":3}]}},
          {"box":[{"table":{"bordered":true,"rows":[[{"blocks":[],"columnSpan":2,"isHeader":true,"rowSpan":3}]]}}]}],"image":"media/x.png","type":"completion"},
         "id":"g","instructions":[],"questions":[{"answers":["x"],"evidence":[2,4],"explanations":[{"kind":"trap","text":"t"}],"id":"q","number":3,"options":[],"paragraph":1,"prompt":[]}],"range":"3"}
        """;

    private static bool IsUnchanged<T>(string json) where T : class
    {
        var value = CoreJson.Read<T>(Encoding.UTF8.GetBytes(json));
        return value is not null && JsonElement.DeepEquals(JsonDocument.Parse(json).RootElement, JsonDocument.Parse(CoreJson.Write(value)).RootElement);
    }

    [TestMethod]
    public void GroupsKeepAllTheirFields()
    {
        Assert.IsTrue(IsUnchanged<QuestionGroup>(Group));
        var group = CoreJson.Read<QuestionGroup>(Encoding.UTF8.GetBytes(Group))!;
        Assert.AreEqual(QuestionKind.Completion, group.Kind);
        Assert.AreEqual("media/x.png", group.Image);
        Assert.AreEqual((2, 4), group.Questions[0].EvidenceRange);
        CollectionAssert.AreEqual(new[] { 3 }, ((QuestionBody.Completion)group.Body).Content.Blanks().ToArray());
    }

    [TestMethod]
    [DataRow("""{"type":"singleChoice","judgement":true}""", QuestionKind.Judgement)]
    [DataRow("""{"type":"singleChoice","judgement":false}""", QuestionKind.SingleChoice)]
    [DataRow("""{"type":"multiChoice","stem":[{"text":"s"}],"options":[{"label":"A","text":"x"}]}""", QuestionKind.MultiChoice)]
    [DataRow("""{"type":"matching","matching":{"content":[],"options":[],"reusable":true,"headings":false}}""", QuestionKind.Matching)]
    [DataRow("""{"type":"matching","matching":{"content":[],"options":[],"reusable":false,"headings":true,"image":"i"}}""", QuestionKind.Headings)]
    [DataRow("""{"type":"labelling","options":[]}""", QuestionKind.ParagraphLocating)]
    [DataRow("""{"type":"labelling","options":[],"image":"media/m.png"}""", QuestionKind.Labelling)]
    public void EveryKindOfGroupIsKnown(string body, QuestionKind kind)
    {
        var json = $$"""{"id":"g","range":"1","instructions":[],"questions":[],"body":{{body}}}""";
        Assert.IsTrue(IsUnchanged<QuestionGroup>(json));
        Assert.AreEqual(kind, CoreJson.Read<QuestionGroup>(Encoding.UTF8.GetBytes(json))!.Kind);
    }

    /// <summary>An older app must not show a question without its answers or options.</summary>
    [TestMethod]
    [DataRow("\"answers\":[\"x\"],", "")]
    [DataRow("\"answers\":[\"x\"]", "\"answers\":null")]
    [DataRow("\"kind\":\"trap\"", "\"kind\":\"other\"")]
    [DataRow("\"kind\":\"trap\"", "\"kind\":2")]
    [DataRow("\"type\":\"completion\"", "\"type\":\"essay\"")]
    [DataRow(",\"type\":\"completion\"", "")]
    [DataRow("\"number\":3", "\"number\":\"3\"")]
    [DataRow("\"number\":3", "\"number\":3.5")]
    [DataRow("{\"blank\":3}", "{\"video\":3}")]
    [DataRow("{\"blank\":3}", "{\"blank\":\"3\"}")]
    [DataRow("{\"box\":", "{\"video\":")]
    public void MissingOrUnknownContentIsAnError(string original, string change)
    {
        Assert.Contains(original, Group);
        Assert.IsNull(CoreJson.Read<QuestionGroup>(Encoding.UTF8.GetBytes(Group.Replace(original, change, StringComparison.Ordinal))));
    }

    [TestMethod]
    public void WordsAreShortLists()
    {
        const string json = """{"segments":[{"speaker":1,"sentences":[{"index":0,"text":"Hi there","start":0,"end":30,"words":[["Hi",1,20],["there",21,30]]}]}]}""";
        Assert.IsTrue(IsUnchanged<Transcript>(json));
        Assert.AreEqual(new TranscriptWord("there", 21, 30), CoreJson.Read<Transcript>(Encoding.UTF8.GetBytes(json))!.Sentences.Single().Words[1]);
        Assert.IsNull(CoreJson.Read<Transcript>(Encoding.UTF8.GetBytes(json.Replace("[\"Hi\",1,20]", "[\"Hi\",1]", StringComparison.Ordinal))));
    }
}
