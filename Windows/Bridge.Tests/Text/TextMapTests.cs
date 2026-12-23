
namespace IELTSExpert.Core.Tests;

[TestClass]
public class TextMapTests
{
    /// <summary>"ab", a blank, "cd", a line break and "e", with the pointer offsets that RichTextBlock reports.</summary>
    private static readonly TextContent Content = TextContent.From([Text("ab"), new Inline.Blank(1), Text("cd"), new Inline.LineBreak(), Text("e")]);
    private static readonly TextMap Map = new(Content, [new(2, 4), new(5, 7), new(8, 10), new(11, 13), new(14, 15)]);

    private static Inline.Text Text(string text) => new(text, new InlineStyle());

    [TestMethod]
    public void EveryPlaceHasTheSameOffsetInBothDirections()
    {
        for (var offset = 0; offset <= Content.Text.Length; offset++) Assert.AreEqual(offset, Map.StoredOffset(Map.PointerOffset(offset)));
    }

    [TestMethod]
    public void PointersBetweenElementsBelongToTheNearestCharacter()
    {
        int[] expected = [0, 0, 0, 1, 2, 2, 3, 3, 3, 4, 5, 5, 6, 6, 6, 7, 7];
        CollectionAssert.AreEqual(expected, Enumerable.Range(0, expected.Length).Select(Map.StoredOffset).ToArray());
    }

    [TestMethod]
    public void SelectionAcrossABlankQuotesIt()
    {
        var span = Map.StoredSpan(3, 9);
        Assert.AreEqual(new TextSpan(1, 3), span);
        Assert.AreEqual("b____c", Content.Quote(span));
    }

    [TestMethod]
    public void BlanksHaveTheirOwnCharacter() => Assert.AreEqual(2, Content.Text.IndexOf(TextContent.BlankCharacter, StringComparison.Ordinal));

    [TestMethod]
    public void HighlightersDoNotCountBlanks()
    {
        Assert.AreEqual(new TextSpan(1, 2), Content.HighlighterSpan(new TextSpan(1, 3)));
        Assert.AreEqual(new TextSpan(2, 4), Content.HighlighterSpan(new TextSpan(3, 4)));
        Assert.AreEqual(new TextSpan(0, 2), Content.HighlighterSpan(new TextSpan(0, 2)));
        Assert.IsNull(Content.HighlighterSpan(new TextSpan(2, 1)));
        // Text can become shorter after an update of the pack.
        Assert.AreEqual(new TextSpan(5, 1), Content.HighlighterSpan(new TextSpan(6, 100)));
        Assert.IsNull(Content.HighlighterSpan(new TextSpan(50, 3)));
    }

    [TestMethod]
    public void EmptyTextHasNoPlaces()
    {
        var map = new TextMap(TextContent.From(""), []);
        Assert.AreEqual(0, map.StoredOffset(5));
        Assert.IsNull(TextContent.From("").HighlighterSpan(new TextSpan(0, 1)));
    }

    [TestMethod]
    public void QuoteIsCutToTheText()
    {
        Assert.AreEqual("cd e", Content.Quote(new TextSpan(3, 100)));
        Assert.AreEqual("", Content.Quote(new TextSpan(100, 3)));
    }

    [TestMethod]
    public void RangesCanBeCombined()
    {
        TextSpan span = new(2, 3), next = new(4, 5);
        Assert.AreEqual((5, false, true, false), (span.End, span.IsEmpty, span.Contains(4), span.Contains(5)));
        Assert.AreEqual((new TextSpan(4, 1), new TextSpan(2, 7)), (span.Intersect(next), span.Union(next)));
        Assert.IsTrue(span.Intersect(new TextSpan(9, 1)).IsEmpty);
        Assert.AreEqual(new TextSpan(3, 0), TextSpan.Between(3, 1));
        Assert.AreEqual((true, false, false), (new EvidenceRequest(1, 2, 0).Contains(2), new EvidenceRequest(1, 2, 0).Contains(3), new EvidenceRequest(1, 2, 0).Contains(null)));
    }
}
