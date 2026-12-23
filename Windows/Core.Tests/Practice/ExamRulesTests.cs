using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Tests.Practice;

/// <summary>What the exam screens do with clicks, and what they show.</summary>
[TestClass]
public class ExamRulesTests
{
    private static readonly QuestionGroup Matching = Make.Group("m", Make.Matching(), Make.Question(1, "A"), Make.Question(2, "B"));
    private static readonly QuestionGroup Other = Make.Group("o", Make.Matching(), Make.Question(3, "A"));
    private static readonly QuestionGroup Multi = Make.Group("c", Make.MultiChoice, Make.Question(4, "B"), Make.Question(5, "D"));

    [TestMethod]
    public void OptionsMoveWithTwoClicks()
    {
        var session = new ExamSession([Make.Unit("u", Matching, Other)]);
        session.TapOption("A", Matching);
        Assert.IsTrue(session.IsPicked("A", Matching));
        Assert.IsFalse(session.IsPicked("A", Other));
        session.TapOption("A", Matching);
        Assert.IsNull(session.Picked, "a second click puts it back");

        session.TapOption("A", Matching);
        session.TapGap(1, Matching, isReusable: false);
        Assert.AreEqual(("A", null), (session.Response(1), session.Picked));
        // From one gap to another.
        session.TapGap(1, Matching, isReusable: false);
        Assert.AreEqual(new OptionPayload("m", "A", 1), session.Picked);
        session.TapGap(2, Matching, isReusable: false);
        Assert.AreEqual(("", "A", null), (session.Response(1), session.Response(2), session.Picked));
        // An option of another group isn't put down.
        session.TapOption("B", Matching);
        session.TapGap(3, Other, isReusable: false);
        Assert.AreEqual(("", null, 3), (session.Response(3), session.Picked, session.Current));
    }

    [TestMethod]
    public void DraggingBackToTheListClearsTheGap()
    {
        var session = new ExamSession([Make.Unit("u", Matching, Other)]);
        session.Place("A", 1, Matching, isReusable: false);
        Assert.IsFalse(session.CanReturn(new OptionPayload("m", "A"), Matching), "it comes from the list");
        Assert.IsFalse(session.CanReturn(new OptionPayload("m", "A", 1), Other));
        session.Return(new OptionPayload("m", "A", 1), Matching);
        Assert.IsFalse(session.IsAnswered(1));
    }

    [TestMethod]
    public void ASecondClickClearsOnlyInTheNativeAppearance()
    {
        var session = new ExamSession([Make.Unit("u", Matching)]);
        session.Choose(1, "A", canClear: false);
        session.Choose(1, "A", canClear: false);
        Assert.AreEqual("A", session.Response(1));
        session.Choose(1, "B", canClear: true);
        Assert.AreEqual("B", session.Response(1));
        session.Choose(1, "B", canClear: true);
        Assert.IsFalse(session.IsAnswered(1));
    }

    [TestMethod]
    public void ReviewMarksRightAndWrongOptions()
    {
        var session = new ExamSession([Make.Unit("u", Matching, Multi)], responses: new Dictionary<int, string> { [1] = "C", [2] = "B", [4] = "D", [5] = "A" });
        Assert.AreEqual(OptionMark.None, session.Mark("A", Matching.Questions[0], Matching), "not before submitting");
        Assert.IsTrue(session.CanToggle("D", Multi));
        Assert.IsFalse(session.CanToggle("C", Multi), "the maximum is chosen");
        session.Submit();
        Assert.IsFalse(session.CanToggle("D", Multi));
        OptionMark[] Marks(QuestionGroup group, int question, params string[] labels) => [.. labels.Select(label => session.Mark(label, group.Questions[question], group))];
        CollectionAssert.AreEqual(new[] { OptionMark.Correct, OptionMark.None, OptionMark.Wrong }, Marks(Matching, 0, "A", "B", "C"));
        CollectionAssert.AreEqual(new[] { OptionMark.None, OptionMark.Correct, OptionMark.None }, Marks(Matching, 1, "A", "B", "C"));
        // The order of the answers doesn't matter in multiple choice.
        CollectionAssert.AreEqual(new[] { OptionMark.Wrong, OptionMark.Correct, OptionMark.None, OptionMark.Correct }, Marks(Multi, 0, "A", "B", "C", "D"));
    }

    [TestMethod]
    public void QuestionsAreFoundOnThePage()
    {
        var unit = Make.Unit("u", Matching, Multi);
        Assert.AreEqual((2, 4, 4, null), (unit.PlaceOf(2), unit.PlaceOf(4), unit.PlaceOf(5), unit.PlaceOf(9)));
        var option = new Option { Label = "B", Text = "a bridge" };
        Assert.AreEqual(("B  a bridge", "a bridge", "C"), (option.FullTitle(), option.ExamTitle(showsLetter: false), new Option { Label = "C", Text = "C" }.FullTitle()));
    }

    [TestMethod]
    public void HeadingsAndEvidenceBelongToParagraphs()
    {
        var headings = Make.Group("h", Make.Matching(isHeadings: true), Make.Question(1, "A") with { Paragraph = 0 }, Make.Question(2, "B") with { Paragraph = 2 });
        // Other matching questions may refer to paragraphs as well.
        var unit = Make.Unit("u", Make.Group("m", Make.Matching(), Make.Question(3, "A") with { Paragraph = 1 }), headings);
        Assert.AreEqual((1, null, 2), (unit.HeadingAbove(0)?.Question.Number, unit.HeadingAbove(1), unit.HeadingAbove(2)?.Question.Number));
        Assert.IsTrue(headings.IsInPassage());
        Assert.IsFalse(unit.Groups[0].IsInPassage());
        Assert.IsFalse((headings with { Questions = [Make.Question(4)] }).IsInPassage());

        static ParagraphContent Paragraph(params int?[] sentences) => new(new PassageParagraph { Role = ParagraphRole.Body, Sentences = [.. sentences.Select(index => new PassageSentence { Index = index, Text = "Text." })] });
        ParagraphContent[] paragraphs = [Paragraph(null, null), Paragraph(0, 1), Paragraph(2, 3)];
        Assert.AreEqual((1, 2, null), (paragraphs.ParagraphOf(1, 2), paragraphs.ParagraphOf(2, 2), paragraphs.ParagraphOf(7, 9)));
    }

    // MARK: Runs

    [TestMethod]
    public async Task OnlyARunningMockExamAsksBeforeLeaving()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var mock = await ExamRun.MockAsync(Subject.Listening, ["l1", "l2"], fixture.Context);
        Assert.IsFalse(mock.AsksBeforeLeaving, "it still waits for Play");
        Assert.IsNull(mock.ControllableAudio(ExamAppearance.Computer));
        mock.Play();
        Assert.IsTrue(mock.AsksBeforeLeaving);
        Assert.IsNull(mock.ControllableAudio(ExamAppearance.Native), "a mock exam can't be paused");
        mock.Submit();
        Assert.IsFalse(mock.AsksBeforeLeaving);
        Assert.IsFalse(mock.CanRetake);
        Assert.IsNotNull(mock.ControllableAudio(ExamAppearance.Computer));

        using var practice = await ExamRun.PracticeAsync("l1", fixture.Context);
        Assert.IsNull(practice.ControllableAudio(ExamAppearance.Computer), "the notice waits for Play");
        Assert.IsNotNull(practice.ControllableAudio(ExamAppearance.Native));
        practice.Play();
        Assert.IsNotNull(practice.ControllableAudio(ExamAppearance.Computer));
        Assert.IsFalse(practice.AsksBeforeLeaving || practice.CanRetake);
        practice.Submit();
        Assert.IsTrue(practice.CanRetake);
        using var mistake = await ExamRun.MistakeAsync("r1", 2, "juice", fixture.Context);
        Assert.IsFalse(mistake.CanRetake);
    }

    [TestMethod]
    public async Task HeaderFollowsTheRecordingOfAMockExam()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MockAsync(Subject.Listening, ["l1", "l2"], fixture.Context);
        run.Start();
        fixture.Time.Advance(1);
        Assert.AreEqual((true, "Playing the instructions"), (run.IsListening, run.RecordingStatus));
        fixture.Time.Advance(5);
        Assert.AreEqual("Playing Part 1", run.RecordingStatus);
        fixture.Time.Advance(40);
        Assert.AreEqual((false, "The recording has ended. Check your answers."), (run.IsListening, run.RecordingStatus));
    }

    [TestMethod]
    public async Task SummaryShowsProgressThenTheResult()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using (var run = await ExamRun.PracticeAsync("r2", fixture.Context))
        {
            run.Session.Respond(3, "road");
            Assert.AreEqual("Passage 2, 1 / 2 answered", run.Summary);
            run.Submit();
            Assert.AreEqual("1 / 2 correct", run.Summary);
        }
        using var mistake = await ExamRun.MistakeAsync("r1", 2, "juice", fixture.Context);
        Assert.AreEqual(L.T("Explanations"), mistake.Summary);
    }

    // MARK: Notes

    [TestMethod]
    public async Task NotesPanelOpensForNewNotesAndClosesAfterTheLastOne()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        var unit = await fixture.Content.Reader.ExamAsync("r1", CancellationToken.None);
        using var notes = new ExamNotes([new NoteList.Source("r1", 1, unit)], fixture.Store);
        var content = new TextContent("Bees above the streets");
        fixture.Store.Annotate("r1", "title", new TextSpan(0, 4), content, null);
        Assert.IsEmpty(notes.Items, "a highlight is no note");
        Assert.IsFalse(notes.IsPresented);

        var id = fixture.Store.Annotate("r1", "title", new TextSpan(11, 3), content, "")!.Value;
        notes.Open(id);
        Assert.AreEqual((true, (long?)id, "the"), (notes.IsPresented, notes.Requested, notes.Items.Single().Annotation.Quote));
        notes.Focused();
        Assert.IsNull(notes.Requested);
        notes.Write(id, "Which ones?");
        notes.Write(id, "");
        Assert.AreEqual("", notes.Items.Single().Annotation.Note, "an emptied note stays a note");

        notes.Delete(id);
        Assert.IsFalse(notes.IsPresented);
        // The field reports what was typed last when it loses the cursor.
        var changes = 0;
        fixture.Store.Changed += _ => changes++;
        notes.Write(id, "Too late");
        Assert.AreEqual((0, 0), (changes, notes.Items.Count));
        notes.IsPresented = true;
        fixture.Store.Annotate("r1", "title", new TextSpan(5, 5), content, null);
        Assert.IsTrue(notes.IsPresented, "it can be open without notes");
    }

    // MARK: Tables

    [TestMethod]
    public void TableCellsFillFreePlaces()
    {
        static TableCell Cell(int columns = 1, int rows = 1) => new() { Blocks = [], IsHeader = false, ColumnSpan = columns, RowSpan = rows };
        var (cells, columns) = TableLayout.Place([[Cell(rows: 2), Cell(columns: 2)], [Cell(), Cell(rows: 5)], [Cell(columns: 2)]]);
        Assert.AreEqual(3, columns);
        CollectionAssert.AreEqual(
            new TableLayout.Placement[] { new(0, 0, 2), new(0, 1, 1, 2), new(1, 1), new(1, 2, 2), new(2, 0, 1, 2) },
            cells.SelectMany(row => row).ToArray());
    }

    [TestMethod]
    public void NarrowColumnsKeepTheirWidth()
    {
        CollectionAssert.AreEqual(new double[] { 50, 60 }, TableLayout.Distribute([50, 60], 200));
        CollectionAssert.AreEqual(new double[] { 50, 175, 175 }, TableLayout.Distribute([50, 600, 300], 400));
        CollectionAssert.AreEqual(new double[] { 100, 100 }, TableLayout.Distribute([500, 300], 200));
        CollectionAssert.AreEqual(new double[] { 20, 50 }, TableLayout.RowHeights(2, [(new(0, 0), 20), (new(1, 0), 30), (new(0, 1, 2), 70)]));
    }
}
