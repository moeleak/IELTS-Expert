using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;

namespace IELTSExpert.Core.Tests.Practice;

[TestClass]
public class SpellingDrillTests
{
    [TestMethod]
    public void MissedWordsReturnUntilCorrect()
    {
        var drill = new SpellingDrill([new SpellingEntry("u", Make.Word("France")), new SpellingEntry("u", Make.Word("director"))]);
        Assert.IsFalse(drill.Check("Frence"));
        Assert.IsNull(drill.Check("France"));
        drill.Advance();
        Assert.AreEqual("director", drill.Current?.Id);
        Assert.IsTrue(drill.Check(" Director "));
        Assert.AreEqual(1, drill.FinishedCount);
        drill.Advance();
        Assert.AreEqual("France", drill.Current?.Id);
        Assert.IsTrue(drill.Check("france"));
        drill.Advance();
        Assert.IsNull(drill.Current);
        Assert.AreEqual((2, 1, 2), (drill.FinishedCount, drill.FirstTryCount, drill.Total));
    }
}

[TestClass]
public class MockPaperTests
{
    private static readonly Catalog Catalog = new()
    {
        Albums = [], Spelling = [], Recall = [],
        Exams = [.. from part in Enumerable.Range(1, 4) from name in new[] { "a", "b" } select new ExamSummary { Id = $"{name}{part}", Subject = Subject.Listening, Title = "", Part = part, QuestionCount = 10, Kinds = [], Media = [] }],
        Writing = [.. from task in new[] { 1, 2 } select new WritingSummary { Id = $"w{task}", Title = "", Task = task, Category = WritingCategory.Map }],
    };

    [TestMethod]
    public void OneFreshUnitIsDrawnForEachPart()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var paper = MockPaper.Draw(Subject.Listening, Catalog, new HashSet<string> { "a1", "b2", "a3", "a4", "b4" }, new Random(seed));
            CollectionAssert.AreEqual(new[] { "b1", "a2", "b3" }, paper!.Take(3).ToList());
            Assert.IsTrue(paper![3] is "a4" or "b4");
        }
        Assert.IsNull(MockPaper.Draw(Subject.Reading, Catalog, new HashSet<string>(), new Random(1)));
        CollectionAssert.AreEqual(new[] { "w1", "w2" }, MockPaper.Draw(Subject.Writing, Catalog, new HashSet<string>(), new Random(1))!.ToList());
    }
}

[TestClass]
public class ExamSessionTests
{
    private static readonly QuestionGroup Matching = Make.Group("m", Make.Matching(), Make.Question(1, "A"), Make.Question(2, "B"));
    private static readonly QuestionGroup Multi = Make.Group("c", Make.MultiChoice, Make.Question(3, "B"), Make.Question(4, "D"));

    private static string Answers(ExamSession session) => string.Join(' ', session.Responses.OrderBy(item => item.Key).Select(item => $"{item.Key}{item.Value}"));

    [TestMethod]
    public void MovingAnOptionClearsItsOldGap()
    {
        var session = new ExamSession([Make.Unit("u", Matching)]);
        session.Place("A", 1, Matching, isReusable: false);
        session.Place("A", 2, Matching, isReusable: false);
        Assert.AreEqual("2A", Answers(session));
        session.Place("A", 1, Matching, isReusable: true);
        Assert.AreEqual("1A 2A", Answers(session));
    }

    [TestMethod]
    public void DraggedOptionsStayInTheirGroup()
    {
        var session = new ExamSession([Make.Unit("u", Matching, Multi)]);
        Assert.IsTrue(session.Place(new OptionPayload("m", "A"), 1, Matching, isReusable: true));
        session.Picked = new OptionPayload("m", "A", Source: 1);
        Assert.IsTrue(session.Place(session.Picked, 2, Matching, isReusable: true));
        Assert.AreEqual("2A", Answers(session));
        Assert.IsNull(session.Picked);
        Assert.IsFalse(session.Place(new OptionPayload("m", "A"), 3, Multi, isReusable: true));
        // Dropped where it came from.
        Assert.IsTrue(session.Place(new OptionPayload("m", "A", Source: 2), 2, Matching, isReusable: true));
        Assert.AreEqual("2A", Answers(session));
    }

    [TestMethod]
    public void MultipleChoiceStopsAtItsLimitAndIsGradedAsASet()
    {
        var session = new ExamSession([Make.Unit("u", Multi)]);
        foreach (var label in new[] { "D", "A", "C" }) session.Toggle(label, Multi);
        Assert.IsTrue(session.ChosenLabels(Multi).SetEquals(["A", "D"]));
        session.Toggle("A", Multi);
        session.Toggle("B", Multi);
        Assert.AreEqual(2, session.Submit().Correct);
        session.Toggle("B", Multi);
        session.ToggleFlag(3);
        Assert.IsTrue(session.ChosenLabels(Multi).SetEquals(["B", "D"]), "answers are final after submitting");
        Assert.IsEmpty(session.Flagged);
    }

    [TestMethod]
    public void CurrentQuestionFollowsTheCursor()
    {
        var session = new ExamSession([Make.Unit("u", Matching, Multi)]);
        session.Type("one", 1, hasCursor: true);
        // Tab: the next field takes the cursor, then the previous one writes its text again.
        session.Current = 2;
        session.Type("one", 1, hasCursor: false);
        Assert.AreEqual((2, "1one"), (session.Current, Answers(session)));
        // The previous field finishes the text of an input method only when it loses the cursor.
        session.Type("ones", 1, hasCursor: false);
        Assert.AreEqual((2, "1ones"), (session.Current, Answers(session)));
        // Unchanged text doesn't take the current question away from one without a field.
        session.Current = 3;
        session.Type("ones", 1, hasCursor: true);
        Assert.AreEqual(3, session.Current);
        session.Type("", 1, hasCursor: true);
        Assert.AreEqual((1, ""), (session.Current, Answers(session)));
        session.Current = 3;
        session.Move(1, 1);
        Assert.AreEqual(2, session.Current);
    }

    [TestMethod]
    public void NavigationCrossesUnits()
    {
        var session = new ExamSession([Make.Unit("a", Matching), Make.Unit("b", Multi)]);
        session.GoTo(2);
        Assert.AreEqual(new FocusRequest(2, 1), session.FocusRequest);
        session.Move(1);
        Assert.AreEqual((1, 3), (session.UnitIndex, session.Current));
        session.Move(5);
        Assert.AreEqual(3, session.Current);
        session.ShowUnit(0);
        Assert.AreEqual(1, session.Current);
        session.ShowUnit(7);
        Assert.AreEqual(0, session.UnitIndex);
    }

    [TestMethod]
    public void TimeLimitEndsTheExam()
    {
        var session = new ExamSession([Make.Unit("u", Multi)], isMock: true, timeLimit: 10, elapsed: 7);
        Assert.IsFalse(session.Advance(2));
        Assert.AreEqual(1, session.Remaining);
        Assert.IsTrue(session.Advance(2));
        session.Submit();
        Assert.IsFalse(session.Advance(2));
        Assert.AreEqual(11, session.Elapsed);
    }

    [TestMethod]
    public void OneActionIsReportedOnceAndOnlyWhenSomethingChanged()
    {
        var session = new ExamSession([Make.Unit("a", Matching), Make.Unit("b", Multi)]);
        var log = new ChangeLog(session);
        session.Place("A", 1, Matching, isReusable: false);
        Assert.AreEqual("Responses", log.Take());
        session.Place(new OptionPayload("m", "A", Source: 1), 2, Matching, isReusable: false);
        Assert.AreEqual("Responses Current", log.Take());
        session.Place("A", 2, Matching, isReusable: false);
        session.Type("A", 2, hasCursor: true);
        session.Current = 2;
        Assert.AreEqual("", log.Take());
        session.GoTo(3);
        Assert.AreEqual("UnitIndex Current FocusRequest", log.Take());
        session.GoTo(3);
        Assert.AreEqual("FocusRequest", log.Take());
        session.Toggle("A", Multi);
        Assert.AreEqual("Responses", log.Take());
        session.Submit();
        session.Submit();
        Assert.AreEqual("Grade", log.Take());
    }

    [TestMethod]
    public void EvidenceCanBeShownAgainAndEndsWithTheUnit()
    {
        var question = Make.Question(1) with { Evidence = [4, 6] };
        var session = new ExamSession([Make.Unit("a", Make.Group("g", Make.Completion, question)), Make.Unit("b", Multi)]);
        session.Locate(Make.Question(2));
        Assert.IsNull(session.Evidence);
        session.Locate(question);
        session.Locate(question);
        Assert.AreEqual(new EvidenceRequest(4, 6, 2), session.Evidence);
        Assert.IsTrue(session.Evidence!.Contains(5) && !session.Evidence.Contains(7) && !session.Evidence.Contains(null));
        session.ShowUnit(1);
        Assert.IsNull(session.Evidence);
        // A question of another unit does the same.
        session.ShowUnit(0);
        session.Locate(question);
        session.GoTo(1);
        Assert.IsNotNull(session.Evidence);
        session.GoTo(session.Units[1].Questions.First().Number);
        Assert.IsNull(session.Evidence);
    }
}

[TestClass]
public class ComputerExamTests
{
    private static readonly ExamUnit Unit = Make.Unit(
        "u",
        Make.Group("g1", Make.Matching(), Make.Question(1), Make.Question(2)) with { Instructions = [new Inline.Text("Choose the correct person, A–C.")] },
        Make.Group("g2", Make.MultiChoice, Make.Question(3), Make.Question(4)) with { Instructions = [new Inline.Text("Choose TWO correct answers.")] });

    [TestMethod]
    public void MultipleChoiceNumbersShareOneMarker()
    {
        CollectionAssert.AreEqual(new[] { "1", "2", "3–4" }, Unit.Markers().Select(marker => marker.Label).ToList());
        CollectionAssert.AreEqual(new[] { true, false }, Unit.Groups.Select(group => group.ShowsOptionLetters()).ToList());
        var headings = Make.Group("h", Make.Matching(isHeadings: true), Make.Question(1)) with { Instructions = [new Inline.Text("The passage has six paragraphs, A–F.")] };
        Assert.IsFalse(headings.ShowsOptionLetters());
        Assert.IsTrue((headings with { Instructions = [new Inline.Text("Write the correct "), new Inline.Text("letter")] }).ShowsOptionLetters());
    }

    [TestMethod]
    public void ArrowsMoveByMarker()
    {
        var session = new ExamSession([Unit]);
        Assert.IsFalse(session.CanStep(-1));
        session.Step(1);
        session.Step(1);
        Assert.AreEqual(3, session.Current);
        Assert.IsFalse(session.CanStep(1));
        session.Current = 4;
        session.Step(-1);
        Assert.AreEqual(2, session.Current);
    }

    [TestMethod]
    public void MarkerIsAnsweredWhenAllItsNumbersAre()
    {
        var session = new ExamSession([Unit]);
        var marker = Unit.Markers().Last();
        session.Toggle("A", Unit.Groups[1]);
        Assert.IsFalse(session.IsAnswered(marker));
        session.Toggle("B", Unit.Groups[1]);
        Assert.IsTrue(session.IsAnswered(marker));
        Assert.AreEqual((2, 2), (session.AnsweredCountIn(Unit), session.AnsweredCount));
    }

    [TestMethod]
    [DataRow(3600.0, "60 minutes remaining")]
    [DataRow(3541.0, "60 minutes remaining")]
    [DataRow(60.0, "1 minute remaining")]
    [DataRow(0.0, "Time is up")]
    [DataRow(-5.0, "Time is up")]
    public void RemainingTimeRoundsUp(double remaining, string expected) => Assert.AreEqual(expected, ExamClock.Text(remaining, 0));

    [TestMethod]
    public void AlertsAtTenAndFiveMinutes()
    {
        Assert.AreEqual("12 minutes elapsed", ExamClock.Text(null, 725));
        CollectionAssert.AreEqual(new[] { false, true, true, false, true, false }, new double?[] { 601, 600, 590, 589, 300, 289 }.Select(ExamClock.IsAlerting).ToList());
        Assert.IsFalse(ExamClock.IsAlerting(null));
    }

    [TestMethod]
    [DataRow(-3.0, "0:00")]
    [DataRow(9.99, "0:09")]
    [DataRow(545.0, "9:05")]
    [DataRow(3750.0, "1:02:30")]
    public void ClockShowsHoursOnlyWhenNeeded(double seconds, string expected) => Assert.AreEqual(expected, Clock.Text(seconds));
}
