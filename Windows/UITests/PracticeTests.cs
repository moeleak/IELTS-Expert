using System.Drawing;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using IELTSExpert.Core;

namespace IELTSExpert.UITests;

/// <summary>Listening and reading in both appearances, from the first answer to the review. The answers come from the pack.</summary>
[TestClass]
public class PracticeTests
{
    private const string Computer = "computer", Native = "native";
    private static readonly string Pack = Environment.GetEnvironmentVariable("PACK_PATH") ?? throw new InvalidOperationException("Set PACK_PATH to the sample pack");
    private static readonly List<ExamUnit> Units = [];
    private static readonly Dictionary<string, List<TranscriptSentence>> Sentences = [];

    private readonly string support = Directory.CreateTempSubdirectory("ieltsexpert 记录-").FullName;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static async Task ReadPack(TestContext context)
    {
        using var content = await CoreMethods.OpenContent(Pack);
        foreach (var exam in content.Catalog().Exams) Units.Add(await content.Exam(exam.Id));
        foreach (var unit in Units.Where(unit => unit.Subject == Subject.Listening)) Sentences[unit.Id] = [.. (await content.Transcript(unit.Id)).Sentences];
    }

    [TestCleanup]
    public void RemoveFiles() => Directory.Delete(support, recursive: true);

    private AppDriver Start(string appearance, string theme = "Light", string language = "en", bool isSilent = true)
    {
        var app = new AppDriver(TestContext, "-SupportDirectory", support, "-UpdateChecks", "NO", "-SilentAudio", isSilent ? "1" : "0", "-PackPath", Pack, "-Language", language, "-Theme", theme, "-ExamAppearance", appearance);
        app.Find("sidebar-listening");
        return app;
    }

    private static ExamUnit Unit(Subject subject, Func<ExamUnit, bool> matches) => Units.First(unit => unit.Subject == subject && matches(unit));

    private static (ExamUnit Unit, QuestionGroup Group) Example(QuestionKind kind)
    {
        var subject = kind is QuestionKind.Judgement or QuestionKind.Headings or QuestionKind.ParagraphLocating ? Subject.Reading : Subject.Listening;
        var unit = Unit(subject, unit => unit.Groups.Any(group => group.Kind == kind));
        return (unit, unit.Groups.First(group => group.Kind == kind));
    }

    private static void Open(AppDriver app, ExamUnit unit)
    {
        app.Click(unit.Subject == Subject.Reading ? "sidebar-reading" : "sidebar-listening");
        app.DoubleClick(app.Find($"unit-{unit.Id}").BoundingRectangle.Center());
        app.Find("questions");
        if (app.Has("start-audio")) app.Click("start-audio");
        app.WaitUntil(() => !app.Has("start-audio"));
    }

    /// <summary>Unlike the real exam, a practice can be left from the options.</summary>
    private static void Close(AppDriver app)
    {
        if (app.Has("exam-options")) app.Click("exam-options");
        app.Click("close-activity");
        app.Find("sidebar-listening");
    }

    private static void Answer(AppDriver app, string appearance, Question question, QuestionGroup group, bool isWrong = false)
    {
        var (number, first, answer) = (question.Number, group.Questions[0].Number, question.Answers[0]);
        switch (group.Body)
        {
            case QuestionBody.Completion:
                app.ClickInto($"blank-{number}");
                Keyboard.Type(isWrong ? "zzz" : answer);
                break;
            case QuestionBody.SingleChoice:
                app.Click($"option-{number}-{(isWrong ? question.Options.First(option => !question.Answers.Contains(option.Label)).Label : answer)}");
                break;
            case QuestionBody.MultiChoice:
                // All questions of the group share one list of options.
                app.Click($"option-{first}-{answer}");
                break;
            case QuestionBody.Labelling:
                app.Click($"option-{number}-{answer}");
                break;
            case QuestionBody.Matching { Content: var matching }:
                var chip = $"chip-{first}-{answer}";
                // All ways must work. The native appearance has a menu in the gap.
                if (appearance == Native)
                {
                    app.Click($"slot-{number}");
                    app.ClickMenu(matching.Options.First(option => option.Label == answer).FullTitle());
                }
                // In the exam style, click the option and then the gap for headings, and drag for the rest.
                else if (matching.Headings)
                {
                    app.Click(chip);
                    app.Click($"slot-{number}");
                }
                else
                {
                    app.Drag(app.Find(chip).BoundingRectangle.Center(), app.Find($"slot-{number}").BoundingRectangle.Center());
                }
                break;
        }
    }

    // MARK: From the answer to the review

    [TestMethod, TestCategory("Scaled")]
    [DataRow(Subject.Reading, "passage")]
    [DataRow(Subject.Listening, "transcript")]
    public void AnswersAreGradedAndExplained(Subject subject, string evidence)
    {
        var unit = Unit(subject, unit => unit.Groups.All(group => group.Kind is QuestionKind.Completion or QuestionKind.Judgement or QuestionKind.SingleChoice) && unit.Questions.All(question => question.EvidenceRange() is not null));
        var questions = unit.Questions.ToList();
        var (wrong, total) = (questions[^1].Number, questions.Count);
        using (var app = Start(Native))
        {
            Open(app, unit);
            if (subject == Subject.Listening)
            {
                app.Click("play-pause");
                app.WaitUntil(() => app.Find("play-pause").Name == "Pause");
                app.Click("play-pause");
                app.WaitUntil(() => app.Find("play-pause").Name == "Play");
            }
            app.Screenshot($"{subject}-start");
            foreach (var group in unit.Groups)
            {
                foreach (var question in group.Questions)
                {
                    app.Click($"number-{question.Number}");
                    Answer(app, Native, question, group, isWrong: question.Number == wrong);
                    app.WaitForStatus($"number-{question.Number}", "Answered");
                }
            }
            // The shortcut also has to work inside a field.
            if (subject == Subject.Listening) Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.ENTER);
            else app.Click("submit");
            app.WaitForText("submit-progress", $"{total}/{total}");
            app.Screenshot($"{subject}-submit");
            app.Click("PrimaryButton");
            app.WaitForText("score", $"{total - 1} / {total}");
            app.WaitForStatus($"number-{wrong}", "Incorrect");
            app.WaitForStatus($"number-{questions[0].Number}", "Correct");
            foreach (var id in new[] { evidence, "questions", "explanations", $"number-{wrong}" }) app.AssertInside(id);
            app.Screenshot($"{subject}-review");

            app.Click($"number-{wrong}");
            app.Click("locate");
            if (subject == Subject.Listening)
            {
                var sentence = $"sentence-{questions[^1].EvidenceRange()!.First}";
                app.WaitForStatus(sentence, "Quote");
                Assert.MatchesRegex(@"^\d+:\d\d ", app.Find(sentence).Name, "Each sentence shows when it starts");
                // The arrow keys go from the current sentence to the others. At the end of the recording it is the last one.
                var sentences = Sentences[unit.Id];
                app.WaitForText("audio-time", CoreMethods.ClockText(sentences[^1].End / 1000.0));
                app.Find($"sentence-{sentences[^1].Index}").Focus();
                app.WaitForFocus($"sentence-{sentences[^1].Index}");
                Keyboard.Type(VirtualKeyShort.UP);
                app.WaitForFocus($"sentence-{sentences[^2].Index}");
                Keyboard.Type(VirtualKeyShort.HOME);
                app.WaitForFocus($"sentence-{sentences[0].Index}");
            }
            Thread.Sleep(600);
            app.Screenshot($"{subject}-evidence");
            app.Click("toggle-explanations");
            app.WaitUntilGone("explanations");
            Close(app);
            app.WaitUntil(() => app.Text($"unit-{unit.Id}").EndsWith($"{total - 1}/{total}", StringComparison.Ordinal));
            app.Close();
        }
        // The record survives a restart.
        using var again = Start(Native);
        again.Click(subject == Subject.Reading ? "sidebar-reading" : "sidebar-listening");
        again.WaitUntil(() => again.Text($"unit-{unit.Id}").EndsWith($"{total - 1}/{total}", StringComparison.Ordinal));
    }

    [TestMethod, TestCategory("Scaled")]
    [DataRow(Computer, "Light", "en")]
    [DataRow(Native, "Light", "en")]
    [DataRow(Native, "Dark", "zh-Hans")]
    public void EveryQuestionKindCanBeAnswered(string appearance, string theme, string language)
    {
        using var app = Start(appearance, theme, language);
        // Element states follow the language of the app.
        var answered = language == "en" ? "Answered" : "已答";
        foreach (var kind in Enum.GetValues<QuestionKind>())
        {
            var (unit, group) = Example(kind);
            Open(app, unit);
            var first = group.Questions[0].Number;
            app.Click($"number-{first}");
            Thread.Sleep(300);
            // In the exam style, the numbers of a multiple-choice question share a cell, which counts as answered once all are chosen.
            foreach (var question in group.Body is QuestionBody.MultiChoice ? group.Questions : [group.Questions[0]]) Answer(app, appearance, question, group);
            app.WaitForStatus($"number-{first}", answered);
            app.Screenshot($"{appearance}-{language}-{kind}");
            Close(app);
        }
    }

    [TestMethod]
    [DataRow(Native)]
    [DataRow(Computer)]
    public void AnswersLookTheSameWhenAPracticeIsOpenedAgain(string appearance)
    {
        var (unit, group) = Example(QuestionKind.Completion);
        var (first, second) = ($"blank-{group.Questions[0].Number}", $"blank-{group.Questions[1].Number}");
        using var app = Start(appearance);
        Open(app, unit);
        app.ClickInto(first);
        Keyboard.Type("one");
        app.ClickInto(second);
        app.WaitForFocus(second);
        app.Screenshot($"{appearance}-typed");
        var typed = app.Ink(first);
        Close(app);
        Open(app, unit);
        app.WaitUntil(() => app.Value(first) == "one");
        app.Screenshot($"{appearance}-again");
        // The number of the question belongs to an empty blank.
        Assert.AreEqual(typed.Width, app.Ink(first).Width, 3);
    }

    /// <summary>A long answer isn't cut off: the field grows with it, and becomes small again.</summary>
    [TestMethod, TestCategory("Scaled")]
    [DataRow(Native)]
    [DataRow(Computer)]
    public void BlanksGrowWithLongAnswers(string appearance)
    {
        var (unit, group) = Example(QuestionKind.Completion);
        var blank = $"blank-{group.Questions[0].Number}";
        using var app = Start(appearance);
        Open(app, unit);
        app.ClickInto(blank);
        var width = app.Place(blank).Width;
        Keyboard.Type("radiocarbon");
        app.WaitUntil(() => app.Value(blank) == "radiocarbon");
        Assert.AreEqual(width, app.Place(blank).Width, 2, "a short answer");
        Keyboard.Type(" dating of bones");
        app.WaitUntil(() => app.Place(blank).Width > width * 1.1);
        app.Screenshot($"{appearance}-long-answer");
        Assert.AreEqual("radiocarbon dating of bones", app.Value(blank));
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(VirtualKeyShort.DELETE);
        app.WaitUntil(() => Math.Abs(app.Place(blank).Width - width) <= 2);
    }

    /// <summary>A column is as wide as its widest text, and at 125% or 150% the borders are rounded to whole points of the screen.</summary>
    [TestMethod, TestCategory("Scaled")]
    [DataRow(Native)]
    [DataRow(Computer)]
    public void WordsInTablesAreNotBroken(string appearance)
    {
        static Block.Table? Table(QuestionGroup group) => (group.Body as QuestionBody.Completion)?.Content[0] as Block.Table;
        var unit = Unit(Subject.Reading, unit => unit.Groups.Any(group => Table(group) is not null));
        var group = unit.Groups.First(group => Table(group) is not null);
        using var app = Start(appearance);
        Open(app, unit);
        app.Click($"number-{group.Questions[^1].Number}");
        Thread.Sleep(600);
        app.Screenshot(appearance);
        // The first column has one word in every row.
        var heights = Table(group)!.Content.Rows.Select((_, row) => app.Place($"{group.Id}/content/0/{row}.0/0").Height).ToList();
        Assert.IsLessThan(1.5 * heights.Min(), heights.Max(), string.Join(", ", heights));
    }

    /// <summary>All other tests use an output that is silent. The machines that run them may have no speakers, and then the app has to say so.</summary>
    [TestMethod]
    [DataRow(Native)]
    [DataRow(Computer)]
    public void MediaPlayerOfWindowsPlaysOrTellsWhyNot(string appearance)
    {
        using var app = Start(appearance, isSilent: false);
        app.Click("sidebar-listening");
        app.DoubleClick(app.Find("unit-sample-l1").BoundingRectangle.Center());
        app.Find("questions");
        // Without speakers the player fails as soon as it has loaded the sound, and the buttons for playing go away.
        SpinWait.SpinUntil(() => app.Has("retry-audio"), TimeSpan.FromSeconds(3));
        app.Click(appearance == Computer ? "start-audio" : app.Has("retry-audio") ? "retry-audio" : "play-pause");
        string? failure = null;
        app.WaitUntil(() => (failure = app.TextNow("audio-failure")) is { Length: > 0 } || app.TextNow("audio-time") is not (null or "" or "0:00"));
        app.Screenshot("sound");
        TestContext.WriteLine($"Failure: “{failure}”");
        Assert.IsTrue(failure is null or "" or "Can’t play the audio: no speakers or headphones were found", failure);
    }

    [TestMethod]
    public void RetakeStartsAgainAndAnswersAreKeptUntilThen()
    {
        var (unit, group) = Example(QuestionKind.Judgement);
        var number = group.Questions[0].Number;
        using var app = Start(Native);
        Open(app, unit);
        Answer(app, Native, group.Questions[0], group);
        app.Click("flag");
        app.WaitForStatus($"number-{number}", "Answered, flagged");
        Close(app);
        Open(app, unit);
        app.WaitForStatus($"number-{number}", "Answered, flagged");
        app.Click("submit");
        app.Screenshot("submit");
        // The numbers in the dialog lead to the questions.
        app.Click($"go-to-{number + 1}");
        app.WaitUntil(() => app.IsSelected($"number-{number + 1}"));
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.ENTER);
        app.Click("PrimaryButton");
        app.Find("score");
        // Opened again, a submitted exercise is still a review.
        Close(app);
        Open(app, unit);
        app.Find("score");
        app.Screenshot("review");
        app.Click("retake");
        app.WaitForStatus($"number-{number}", "Unanswered");
        Assert.IsFalse(app.Has("score"));
        // A retake without answers leaves nothing. One with answers is continued.
        Close(app);
        Open(app, unit);
        app.Click("retake");
        app.WaitForStatus($"number-{number}", "Unanswered");
        Answer(app, Native, group.Questions[0], group);
        Close(app);
        Open(app, unit);
        app.WaitForStatus($"number-{number}", "Answered");
        Assert.IsFalse(app.Has("score"));
    }

    [TestMethod]
    public void SpacePlaysTheRecordingInAReview()
    {
        var (unit, group) = Example(QuestionKind.Completion);
        using var app = Start(Native);
        Open(app, unit);
        void IsPlaying(bool expected) => app.WaitUntil(() => app.Find("play-pause").Name == (expected ? "Pause" : "Play"));
        void Space(bool leadsToPlaying)
        {
            Keyboard.Type(VirtualKeyShort.SPACE);
            IsPlaying(leadsToPlaying);
        }

        // An answer can contain spaces.
        app.ClickInto($"blank-{group.Questions[0].Number}");
        Keyboard.Type("a b");
        app.WaitUntil(() => app.Value($"blank-{group.Questions[0].Number}") == "a b");
        IsPlaying(false);

        // Submitted with the keyboard, which then belongs to any other control. Enter doesn't mean the first unanswered question.
        // Nor does it submit while the keys that opened the dialog are still held.
        Keyboard.Press(VirtualKeyShort.CONTROL);
        Keyboard.Press(VirtualKeyShort.ENTER);
        app.WaitForFocus("PrimaryButton");
        for (var repetition = 0; repetition < 5; repetition++)
        {
            Keyboard.Press(VirtualKeyShort.ENTER);
            Thread.Sleep(50);
        }
        Keyboard.Release(VirtualKeyShort.ENTER);
        Keyboard.Release(VirtualKeyShort.CONTROL);
        Thread.Sleep(500);
        Assert.IsTrue(app.Has("PrimaryButton") && !app.Has("score"));
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.Find("score");
        Thread.Sleep(500);
        Space(leadsToPlaying: true);
        Space(leadsToPlaying: false);
        Assert.IsTrue(app.Has("score"));

        // Buttons that were clicked don't take the key.
        app.Click("play-pause");
        IsPlaying(true);
        Space(leadsToPlaying: false);
        app.Click("toggle-explanations");
        app.WaitUntilGone("explanations");
        Space(leadsToPlaying: true);
        Assert.IsFalse(app.Has("explanations"));
        Space(leadsToPlaying: false);
        var sentences = Sentences[unit.Id].Select(sentence => $"sentence-{sentence.Index}").ToList();
        app.Click(sentences[0]);
        IsPlaying(true);
        Space(leadsToPlaying: false);

        // From one sentence to the next with the keyboard: Enter plays it, and Space is for the recording.
        app.Find(sentences[0]).Focus();
        Keyboard.Type(VirtualKeyShort.DOWN);
        app.WaitForFocus(sentences[1]);
        Space(leadsToPlaying: true);
        Space(leadsToPlaying: false);
        Keyboard.Type(VirtualKeyShort.ENTER);
        IsPlaying(true);
        Space(leadsToPlaying: false);

        // From one question to the next, the focus goes to the answers by itself.
        for (var count = 1; count < unit.Questions.Count(); count++)
        {
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.OEM_6);
            Thread.Sleep(300);
            Space(leadsToPlaying: true);
            Space(leadsToPlaying: false);
        }
        // The slider has no use for the key.
        app.Find("play-pause").Focus();
        Keyboard.Type(VirtualKeyShort.TAB);
        Keyboard.Type(VirtualKeyShort.TAB);
        app.WaitForFocus("audio-position");
        Space(leadsToPlaying: true);
        Space(leadsToPlaying: false);

        // Someone who goes to a button with the Tab key still presses it with Space.
        app.Find("toggle-explanations").Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.SHIFT, VirtualKeyShort.TAB);
        Keyboard.Type(VirtualKeyShort.TAB);
        app.WaitForFocus("toggle-explanations");
        Keyboard.Type(VirtualKeyShort.SPACE);
        app.Find("explanations");
        IsPlaying(false);

        // Opened from the list with the keyboard.
        Close(app);
        app.Click($"unit-{unit.Id}");
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.Find("score");
        Thread.Sleep(500);
        Space(leadsToPlaying: true);
        Assert.IsTrue(app.Has("score"));
    }

    // MARK: Matching

    [TestMethod, TestCategory("Scaled")]
    [DataRow(Computer)]
    [DataRow(Native)]
    public void OptionsMoveBetweenGapsAndBack(string appearance)
    {
        var (unit, group) = Example(QuestionKind.Matching);
        var matching = ((QuestionBody.Matching)group.Body).Content;
        var (first, second) = (group.Questions[0].Number, group.Questions[1].Number);
        var option = matching.Options[1];
        using var app = Start(appearance);
        Open(app, unit);
        Point Center(string id) => app.Find(id).BoundingRectangle.Center();
        var chip = $"chip-{first}-{option.Label}";
        app.Click($"number-{first}");
        Thread.Sleep(500);
        app.Drag(Center(chip), Center($"slot-{first}"));
        app.WaitForStatus($"number-{first}", "Answered");
        app.Screenshot($"{appearance}-first");
        if (appearance == Native)
        {
            app.Click($"slot-{first}");
            app.ClickMenu("Clear");
            app.WaitForStatus($"number-{first}", "Unanswered");
            return;
        }
        app.Drag(Center($"slot-{first}"), Center($"slot-{second}"));
        app.WaitForStatus($"number-{second}", "Answered");
        app.WaitForStatus($"number-{first}", "Unanswered");
        app.Screenshot($"{appearance}-second");
        // Back to the list, which removes the answer.
        app.Drag(Center($"slot-{second}"), Center($"chip-{first}-{matching.Options[0].Label}"));
        app.WaitForStatus($"number-{second}", "Unanswered");
        app.Screenshot($"{appearance}-back");
    }

    // MARK: Keyboard

    /// <summary>The highlighted question must be the one with the cursor, not the one that the cursor just left.</summary>
    [TestMethod]
    [DataRow(Computer)]
    [DataRow(Native)]
    public void CurrentQuestionFollowsTheCursor(string appearance)
    {
        // Two blanks, then a question without a field.
        var unit = Unit(Subject.Listening, unit => unit.Groups.Length > 1 && unit.Groups[0] is { Kind: QuestionKind.Completion, Questions.Length: 2 } && unit.Groups[1].Kind != QuestionKind.Completion);
        var numbers = unit.Questions.Select(question => question.Number).ToList();
        using var app = Start(appearance);
        Open(app, unit);
        void AssertCurrent(int index, string step) => app.WaitUntil(() => numbers.Where(number => app.Has($"number-{number}") && app.IsSelected($"number-{number}")).SequenceEqual([numbers[index]]), step);

        app.Click($"number-{numbers[0]}");
        AssertCurrent(0, "click");
        // The cursor follows the number.
        Thread.Sleep(500);
        Keyboard.Type(VirtualKeyShort.TAB);
        AssertCurrent(1, "Tab from an empty field");
        Keyboard.TypeSimultaneously(VirtualKeyShort.SHIFT, VirtualKeyShort.TAB);
        AssertCurrent(0, "Shift-Tab");
        Keyboard.Type("one");
        Keyboard.Type(VirtualKeyShort.TAB);
        AssertCurrent(1, "Tab after typing");
        app.Screenshot(appearance);
        Keyboard.Type("two");
        Keyboard.Type(VirtualKeyShort.ENTER);
        AssertCurrent(2, "Return after typing");
        Assert.AreEqual(("one", "two"), (app.Value($"blank-{numbers[0]}"), app.Value($"blank-{numbers[1]}")));

        // Ctrl with a bracket.
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.OEM_4);
        AssertCurrent(1, "previous question");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_D);
        app.WaitForStatus($"number-{numbers[1]}", "Answered, flagged");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.OEM_6);
        AssertCurrent(2, "next question");
    }

    /// <summary>The numbers are one stop for the Tab key. The arrow keys go from one to the next, and the space bar chooses.</summary>
    [TestMethod]
    [DataRow(Computer)]
    [DataRow(Native)]
    public void ArrowKeysGoThroughTheNumbers(string appearance)
    {
        var unit = Unit(Subject.Reading, unit => unit.Groups[0].Kind == QuestionKind.Judgement && unit.Questions.Count() > 3);
        var numbers = unit.Questions.Select(question => $"number-{question.Number}").ToList();
        using var app = Start(appearance);
        Open(app, unit);
        app.Find(numbers[0]).Focus();
        app.WaitForFocus(numbers[0]);
        Keyboard.Type(VirtualKeyShort.RIGHT);
        app.WaitForFocus(numbers[1]);
        Keyboard.Type(VirtualKeyShort.RIGHT);
        app.WaitForFocus(numbers[2]);
        Keyboard.Type(VirtualKeyShort.LEFT);
        app.WaitForFocus(numbers[1]);
        Assert.IsTrue(app.IsSelected(numbers[0]));
        Keyboard.Type(VirtualKeyShort.END);
        app.WaitForFocus(numbers[^1]);
        Keyboard.Type(VirtualKeyShort.HOME);
        app.WaitForFocus(numbers[0]);
        Keyboard.Type(VirtualKeyShort.RIGHT);
        app.WaitForFocus(numbers[1]);
        app.Screenshot(appearance);
        Keyboard.Type(VirtualKeyShort.SPACE);
        app.WaitUntil(() => app.IsSelected(numbers[1]));
    }

    /// <summary>Another text size creates the fields again. Typing has to go on where it stopped.</summary>
    [TestMethod]
    public void TypingGoesOnInAnotherTextSize()
    {
        var (unit, group) = Example(QuestionKind.Completion);
        var number = group.Questions[0].Number;
        using var app = Start(Native);
        Open(app, unit);
        app.Click($"number-{number}");
        Thread.Sleep(500);
        Keyboard.Type("ac");
        Keyboard.Type(VirtualKeyShort.LEFT);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.OEM_PLUS);
        Thread.Sleep(500);
        Keyboard.Type("b");
        app.WaitUntil(() => app.Value($"blank-{number}") == "abc");
        // The slider takes the keyboard for a while.
        app.Click("text-size");
        app.Find("text-size-slider").AsSlider().Value = 20;
        Thread.Sleep(500);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("text-size-slider");
        Thread.Sleep(500);
        Keyboard.Type("x");
        app.WaitUntil(() => app.Value($"blank-{number}") == "abxc");
    }

    /// <summary>Two choices in the options, during which the exam isn't visible, must not lose the place on the page.</summary>
    [TestMethod]
    public void PagesKeepTheirPlaceInAnotherTextSize()
    {
        var unit = Unit(Subject.Reading, unit => unit.Questions.Count() > 3);
        using var app = Start(Computer);
        Open(app, unit);
        app.Find("questions").Patterns.Scroll.Pattern.SetScrollPercent(-1, 60);
        double Place() => app.Find("questions").Patterns.Scroll.Pattern.VerticalScrollPercent.Value;
        app.WaitUntil(() => Place() > 50);
        app.Click("exam-options");
        app.Click("option-text-size");
        app.Click("text-size-Large");
        Thread.Sleep(300);
        app.Click("text-size-ExtraLarge");
        Thread.Sleep(300);
        Assert.AreEqual("Selected", app.Status("text-size-ExtraLarge"));
        app.Screenshot("options");
        app.Click("close-options");
        app.WaitUntil(() => app.Has("questions") && Math.Abs(Place() - 60) < 6);
        app.Screenshot("after");
    }

    /// <summary>The same keys submit an exercise, but not while someone writes a note.</summary>
    [TestMethod]
    public void NativeNotesAreSavedWithTheKeyboard()
    {
        var unit = Unit(Subject.Reading, unit => unit.Passage?.Paragraphs.Length > 2);
        using var app = Start(Native);
        Open(app, unit);
        // The title fills the whole width, but there is nothing to select after its words.
        var title = app.Place("title");
        Assert.AreEqual("IBeam", app.CursorAt(app.Words("title", Words(app, "title", 0)).Center()));
        Assert.AreEqual("Arrow", app.CursorAt(new Point(title.Right - 10, title.Center().Y)));

        SelectText(app, CoreMethods.ParagraphAnchor(0), 0);
        app.Click("annotate-note");
        app.Find("note-field");
        Thread.Sleep(500);
        Keyboard.Type("two");
        Keyboard.Type(VirtualKeyShort.ENTER);
        Keyboard.Type("lines");
        app.Screenshot("note");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.ENTER);
        app.WaitUntilGone("note-field");
        Assert.IsFalse(app.Has("PrimaryButton"));
        // The flyout still takes clicks while it fades out.
        Thread.Sleep(1000);
        var place = app.Words(CoreMethods.ParagraphAnchor(0), Words(app, CoreMethods.ParagraphAnchor(0), 0));
        // A click on it opens the note again.
        app.Click(place.Center());
        app.WaitUntil(() => app.Lines("note-field") == "two\nlines");
        Assert.IsGreaterThanOrEqualTo(place.Bottom, app.Find("note-field").BoundingRectangle.Top);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("note-field");

        // Everything is below the text, also at the end of the page, where it reaches out of the window. The page doesn't move for it.
        var last = CoreMethods.ParagraphAnchor(unit.Passage!.Paragraphs.Length - 1);
        app.Window.Patterns.Transform.Pattern.Resize(1000, 640);
        Thread.Sleep(500);
        app.Find(last).Patterns.ScrollItem.PatternOrDefault?.ScrollIntoView();
        AppDriver.Move(app.Find("passage").BoundingRectangle.Center());
        Mouse.Scroll(-20);
        Thread.Sleep(500);
        app.Screenshot("end");
        var line = app.Find(last).BoundingRectangle;
        var words = SelectText(app, last, 0);
        Assert.IsGreaterThanOrEqualTo(app.Words(last, words).Bottom, app.Find("annotate-note").BoundingRectangle.Top);
        app.Click("annotate-note");
        var field = app.Find("note-field").BoundingRectangle;
        app.Screenshot("note-at-the-end");
        Assert.IsGreaterThanOrEqualTo(app.Words(last, words).Bottom, field.Top);
        Assert.AreEqual(line, app.Find(last).BoundingRectangle);
    }

    // MARK: Exam style

    /// <summary>The pointer never changes by itself, and not in the middle of something that can be clicked.</summary>
    [TestMethod, TestCategory("Scaled")]
    [DataRow(Computer)]
    [DataRow(Native)]
    public void PointerIsSteady(string appearance)
    {
        var (unit, group) = Example(QuestionKind.Judgement);
        using var app = Start(appearance);
        Open(app, unit);
        var failures = new List<string>();
        TestContext.WriteLine(AppDriver.DescribeCursors());
        // At rest, while the clock goes on. Every second it leads to a new layout, after which WinUI likes to show the arrow.
        void Rest(string name, Point place, string expected)
        {
            var first = app.CursorAt(place);
            var seen = AppDriver.Cursors(TimeSpan.FromSeconds(3.2));
            if (first != expected || seen.Count != 1) failures.Add($"{name} at {place}: {first}, then {string.Join(", ", seen.Select(entry => $"{entry.Time:HH:mm:ss.fff} {entry.Name}"))}");
        }
        var word = unit.Passage!.Paragraphs[0].Sentences[0].Text.Split(' ')[0];
        Rest("passage", app.Words(CoreMethods.ParagraphAnchor(0), word).Center(), "IBeam");
        var option = app.Place($"option-{group.Questions[0].Number}-{AnswerOption(group)}");
        Rest("option", option.Center(), "Arrow");
        Rest("beside the text", new Point(app.Place("passage").Right - 14, app.Place("passage").Bottom - 20), "Arrow");
        // The pointer passes the mark, the letters and the room beside them.
        option.Inflate(-3, -3);
        var row = app.Sweep(option, step: 5, row: option.Height);
        if (!row.EndsWith($": {option.Left} Arrow{Environment.NewLine}", StringComparison.Ordinal)) failures.Add($"option: {row}");
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    private static string AnswerOption(QuestionGroup group) => group.Questions[0].Answers[0];

    /// <summary>Notes, contrast and the submission page; submitting leads to the native review.</summary>
    [TestMethod, TestCategory("Scaled")]
    public void ExamStyleUntilSubmission()
    {
        var unit = Unit(Subject.Reading, unit => unit.Groups.Any(group => group.Kind == QuestionKind.Judgement));
        using var app = Start(Computer);
        Open(app, unit);
        app.Screenshot("reading");
        SelectText(app, CoreMethods.ParagraphAnchor(0), 0);
        app.Screenshot("selection");
        app.Click("annotate-note");
        app.Find("note-field");
        // Without a click on the field, because a new note has to have the cursor.
        Thread.Sleep(500);
        Keyboard.Type("Check this");
        Keyboard.Type(VirtualKeyShort.ENTER);
        Keyboard.Type("again");
        app.WaitUntil(() => app.Lines("note-field") == "Check this\nagain");
        app.Screenshot("note");
        app.Click("exam-notes");
        app.WaitUntilGone("note-field");
        // A click into the note and out of it saves it, and must not drop the second line.
        foreach (var _ in new[] { 1, 2 })
        {
            app.Click("exam-notes");
            app.WaitUntil(() => app.Has("note-field") && app.Lines("note-field") == "Check this\nagain");
            app.ClickInto("note-field");
            app.Click("exam-notes");
            app.WaitUntilGone("note-field");
        }

        // Text of the questions: highlight it, then find the highlight with a click.
        var instructions = $"{unit.Groups[0].Id}/instructions";
        var words = SelectText(app, instructions, 0);
        app.Click("annotate-highlight");
        app.WaitUntilGone("annotate-highlight");
        Thread.Sleep(600);
        app.Click(app.Words(instructions, words).Center());
        app.Find("annotate-delete");
        app.Screenshot("highlight");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("annotate-delete");

        foreach (var contrast in new[] { "WhiteOnBlack", "YellowOnBlack", "BlackOnWhite" })
        {
            app.Click("exam-options");
            Thread.Sleep(200);
            if (contrast == "WhiteOnBlack") app.Screenshot("options");
            app.Click("option-contrast");
            app.Click($"contrast-{contrast}");
            Thread.Sleep(200);
            if (contrast == "WhiteOnBlack") app.Screenshot("options-contrast");
            app.Click("close-options");
            Thread.Sleep(400);
            if (contrast != "BlackOnWhite") app.Screenshot($"contrast-{contrast}");
        }
        app.Click("exam-options");
        app.Click("option-text-size");
        app.Click("text-size-ExtraLarge");
        app.Click("close-options");
        Thread.Sleep(400);
        app.Screenshot("extra-large");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_0);
        Thread.Sleep(400);

        app.Click("submit");
        app.WaitForText("submission-summary", $"You have answered 0 of {unit.Questions.Count()} questions.");
        app.Screenshot("submission");
        app.Click("previous");
        app.WaitUntilGone("confirm-submit");
        app.Click("submit");
        app.Click("confirm-submit");
        app.WaitForText("score", $"0 / {unit.Questions.Count()}");
        app.Screenshot("review");
    }

    [TestMethod]
    public void NoticeWaitsBeforeListening()
    {
        var (unit, group) = Example(QuestionKind.Completion);
        using var app = Start(Computer);
        app.DoubleClick(app.Find($"unit-{unit.Id}").BoundingRectangle.Center());
        app.Find("start-audio");
        app.Screenshot("notice");
        app.WaitForFocus("start-audio");
        // Nothing below the notice reacts.
        Assert.IsFalse(app.Find("exam-options").IsEnabled);
        Assert.IsFalse(app.Find($"blank-{group.Questions[0].Number}").IsEnabled);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_P);
        Thread.Sleep(300);
        Assert.IsTrue(app.Has("start-audio"));
        // Play has the focus.
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.WaitUntilGone("start-audio");
        app.WaitUntil(() => app.Find("play-pause").Name == "Pause");
        app.Screenshot("playing");
        // The slider has all of the room in the header, and is still useful when there is little.
        var width = app.Find("audio-position").BoundingRectangle.Width;
        Assert.IsGreaterThan(300, width);
        app.Window.Patterns.Transform.Pattern.Resize(1580, 820);
        app.WaitUntil(() => Math.Abs(app.Find("audio-position").BoundingRectangle.Width - width - 300) <= 4);
        app.Screenshot("wide");
        app.Window.Patterns.Transform.Pattern.Resize(900, 700);
        app.AssertInside("exam-notes");
        Thread.Sleep(300);
        app.Screenshot("narrow");
        Assert.IsGreaterThan(80, app.Find("audio-position").BoundingRectangle.Width);
        app.Click("exam-notes");
        app.AssertInside("notes-panel");
        Thread.Sleep(300);
        app.Screenshot("narrow-notes");
        Assert.IsGreaterThan(60, app.Find("audio-position").BoundingRectangle.Width);
        app.Click("exam-notes");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_P);
        app.WaitUntil(() => app.Find("play-pause").Name == "Play");
        app.Click("exam-options");
        app.Click("close-activity");
        app.Find("sidebar-listening");
    }

    /// <summary>Choosing Note must put the cursor into the new note, wherever the other notes are and whether or not the panel is open.</summary>
    [TestMethod, TestCategory("Scaled")]
    public void NewNotesTakeTheCursor()
    {
        var unit = Unit(Subject.Reading, unit => unit.Passage?.Paragraphs.Length > 2);
        using var app = Start(Computer);
        Open(app, unit);
        List<string> Notes() => [.. app.FindAll("note-field").Select(field => field.Patterns.Value.Pattern.Value.Value)];
        void Add(int paragraph, string? text)
        {
            var count = Notes().Count;
            // Another place in the paragraph for each note.
            SelectText(app, CoreMethods.ParagraphAnchor(paragraph), count * 3);
            app.Click("annotate-note");
            app.WaitUntil(() => Notes().Count == count + 1);
            Thread.Sleep(500);
            if (text is not null) Keyboard.Type(text);
            Thread.Sleep(300);
        }

        Add(1, null);
        Assert.AreSequenceEqual([""], Notes());
        Add(2, "below");
        Assert.AreSequenceEqual(["", "below"], Notes());
        app.Screenshot("second");
        app.Click("exam-notes");
        app.WaitUntilGone("note-field");
        SelectText(app, CoreMethods.ParagraphAnchor(0), 0);
        app.Click("annotate-note");
        app.WaitUntil(() => Notes().Count == 3);
        Thread.Sleep(500);
        Keyboard.Type("above");
        // Notes are listed in the order of the text.
        app.WaitUntil(() => Notes().SequenceEqual(["above", "", "below"]));
        app.Screenshot("order");

        // Deleting the last note closes the panel, which can still be opened without notes.
        for (var left = 2; left >= 0; left--)
        {
            app.Click(app.FindAll("delete-note")[0].BoundingRectangle.Center());
            app.WaitUntil(() => Notes().Count == left, $"{left} notes are left");
        }
        app.WaitUntilGone("notes-panel");
        app.Click("exam-notes");
        app.Find("notes-panel");
        app.Screenshot("empty");
    }

    /// <summary>The options cover the whole exam, so nothing below may receive what is typed. Afterwards typing goes on where it stopped.</summary>
    [TestMethod]
    public void OptionsCoverTheExam()
    {
        var unit = Unit(Subject.Reading, unit => unit.Groups.Any(group => group.Kind == QuestionKind.Completion));
        var blank = $"blank-{unit.Groups.First(group => group.Kind == QuestionKind.Completion).Questions[0].Number}";
        using var app = Start(Computer);
        Open(app, unit);
        app.Click(blank.Replace("blank", "number", StringComparison.Ordinal));
        Thread.Sleep(500);
        Keyboard.Type("a");
        app.Click("exam-options");
        app.Find("close-options");
        Assert.IsFalse(app.Has("passage"));
        Keyboard.Type("b");
        app.AssertInMiddle("option-contrast", "option-contrast");
        app.Screenshot("cover");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("close-options");
        Thread.Sleep(300);
        Keyboard.Type("c");
        app.WaitUntil(() => app.Value(blank) == "ac");

        // Another contrast creates the field again, which still gets the cursor back.
        app.Click("exam-options");
        app.Click("option-contrast");
        app.Click("contrast-WhiteOnBlack");
        app.Click("close-options");
        app.WaitUntilGone("close-options");
        Thread.Sleep(500);
        Keyboard.Type("d");
        app.WaitUntil(() => app.Value(blank) == "acd");
        app.Screenshot("after");

        // The cursor stays in the blank when another question becomes the current one. Giving it back must not change that.
        var other = $"number-{unit.Groups.First(group => group.Kind != QuestionKind.Completion).Questions[0].Number}";
        app.Click(other);
        app.WaitUntil(() => app.IsSelected(other));
        app.Click("exam-options");
        app.Click("close-options");
        app.WaitUntilGone("close-options");
        Thread.Sleep(500);
        Assert.IsTrue(app.IsSelected(other));
    }

    // MARK: High contrast

    /// <summary>Answered, current, right and wrong have to look different without colours. The pictures show it.</summary>
    [TestMethod]
    public void StatesAreVisibleInHighContrast()
    {
        var unit = Unit(Subject.Listening, unit => unit.Groups.All(group => group.Kind is QuestionKind.Completion or QuestionKind.Judgement or QuestionKind.SingleChoice) && unit.Questions.All(question => question.EvidenceRange() is not null));
        using var contrast = new HighContrast();
        using var app = Start(Native, theme: "Default");
        app.Screenshot("library");
        Open(app, unit);
        foreach (var group in unit.Groups)
        {
            var question = group.Questions[0];
            app.Click($"number-{question.Number}");
            Thread.Sleep(300);
            Answer(app, Native, question, group, isWrong: group == unit.Groups[^1]);
            app.WaitForStatus($"number-{question.Number}", "Answered");
        }
        app.Click("flag");
        app.Screenshot("answers");
        app.Click("submit");
        app.WaitForFocus("PrimaryButton");
        Thread.Sleep(500);
        app.Screenshot("dialog");
        app.Click("PrimaryButton");
        app.Find("score");
        app.Click($"number-{unit.Groups[^1].Questions[0].Number}");
        app.Click("locate");
        Thread.Sleep(600);
        app.Screenshot("review");
        Close(app);
        app.Click("settings");
        app.Click("settings-appearance");
        Thread.Sleep(400);
        app.Screenshot("settings");
    }

    // MARK: Images and sizes

    [TestMethod]
    public void ImagesAreEnlargedAndTextBecomesBigger()
    {
        var (unit, _) = Example(QuestionKind.Labelling);
        using var app = Start(Native);
        Open(app, unit);
        app.Click("question-image");
        app.Find("zoom");
        Thread.Sleep(500);
        app.Screenshot("image");
        app.Click("CloseButton");
        app.WaitUntilGone("zoom");
        var number = unit.Questions.First().Number;
        app.Click("text-size");
        app.Find("text-size-slider").AsSlider().Value = 20;
        Thread.Sleep(500);
        app.Screenshot("text-size");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("text-size-slider");
        app.Click($"number-{number}");
        Thread.Sleep(300);
        app.Screenshot("big");
    }

    /// <summary>Selects two words of a text.</summary>
    /// <param name="skipping">The number of words before them.</param>
    private static string SelectText(AppDriver app, string id, int skipping)
    {
        var selection = Words(app, id, skipping);
        var place = app.Words(id, selection);
        app.Drag(place.Start(), place.End());
        app.Find("annotate-note");
        return selection;
    }

    private static string Words(AppDriver app, string id, int skipping)
    {
        var words = app.Find(id).Patterns.Text.Pattern.DocumentRange.GetText(-1).Split([' ', '\r', '\n', '\u00a0'], StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Skip(skipping).Take(2));
    }
}
