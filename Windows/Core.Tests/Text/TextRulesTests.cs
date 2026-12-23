using IELTSExpert.Core.Model;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Tests.Text;

[TestClass]
public class TextRulesTests
{
    [TestMethod]
    public void SentencesKeepTheirPositionsInUtf16()
    {
        static PassageSentence Sentence(int? index, string text) => new() { Index = index, Text = text };
        var content = new ParagraphContent(new PassageParagraph { Role = ParagraphRole.Body, Sentences = [Sentence(null, "Note."), Sentence(4, "Tea ☕️ first."), Sentence(5, "Then milk."), Sentence(6, "End.")] });
        Assert.AreEqual("Note. Tea ☕️ first. Then milk. End.", content.Text);
        var range = content.Range(5, 6)!.Value;
        Assert.AreEqual("Then milk. End.", content.Text.Substring(range.Start, range.Length));
        Assert.IsNull(content.Range(9, 12));
    }

    private static ExamUnit Unit()
    {
        var passage = new Passage { Title = "Title", Paragraphs = [.. Enumerable.Range(0, 12).Select(_ => new PassageParagraph { Role = ParagraphRole.Body, Sentences = [new PassageSentence { Text = "Text" }] })] };
        // Identifiers are in the opposite order of the questions, as they are in real packs now and then.
        return Make.Unit(
            "u",
            Make.Group("g9", Make.Completion, Make.Question(1) with { Id = "q9" }),
            Make.Group("g1", new QuestionBody.SingleChoice(), Make.Question(2) with { Id = "q8" }, Make.Question(3) with { Id = "q2" })) with
        { Passage = passage };
    }

    [TestMethod]
    public void NoteListIsInTheOrderOfTheText()
    {
        using var database = new RecordDatabase(":memory:");
        var store = new RecordStore(database, "pack");
        var content = new TextContent("Some text to write about.");
        store.Annotate("u", "q2/prompt", new TextSpan(0, 4), content, "last");
        store.Annotate("u", "paragraph/3", new TextSpan(5, 4), content, "second");
        store.Annotate("u", "paragraph/3", new TextSpan(0, 4), content, "first");
        store.Annotate("u", "title", new TextSpan(0, 4), content, null);
        store.Annotate("v", "title", new TextSpan(0, 4), content, "next part");
        var notes = NoteList.Read([new NoteList.Source("u", 1, Unit()), new NoteList.Source("v", 2, Unit() with { Id = "v" })], store);
        CollectionAssert.AreEqual(new[] { "1 first", "1 second", "1 last", "2 next part" }, notes.Select(item => $"{item.Part} {item.Annotation.Note}").ToArray());
    }
}
