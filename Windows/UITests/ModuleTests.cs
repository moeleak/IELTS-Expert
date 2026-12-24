using System.Drawing;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace IELTSExpert.UITests;

/// <summary>Writing, spelling, recall, mock exams and the records.</summary>
[TestClass]
public class ModuleTests
{
    private const string Computer = "computer", Native = "native", Sentence = "The diagrams show how a solar panel works.";
    private static readonly string Pack = Environment.GetEnvironmentVariable("PACK_PATH") ?? throw new InvalidOperationException("Set PACK_PATH to the sample pack");

    private readonly string support = Directory.CreateTempSubdirectory("ieltsexpert 记录-").FullName;

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void RemoveFiles() => Directory.Delete(support, recursive: true);

    private AppDriver Start(string appearance = Native, string theme = "Light", string language = "en")
    {
        var app = new AppDriver(TestContext, "-SupportDirectory", support, "-UpdateChecks", "NO", "-SilentAudio", "1", "-PackPath", Pack, "-Language", language, "-Theme", theme, "-ExamAppearance", appearance);
        app.Find("sidebar-listening");
        return app;
    }

    private static void Open(AppDriver app, string section, string unit)
    {
        app.Click($"sidebar-{section}");
        app.DoubleClick(app.Find($"unit-{unit}").BoundingRectangle.Center());
    }

    /// <summary>The rows of the history or the mistakes, from top to bottom.</summary>
    private static IReadOnlyList<string> Rows(AppDriver app, string list) =>
        [.. app.Find(list).FindAllDescendants(factory => factory.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem)).OrderBy(row => row.BoundingRectangle.Y).Select(row => row.Name)];

    private static void WaitForRows(AppDriver app, string list, int count) => app.WaitUntil(() => app.Has(list) && Rows(app, list).Count == count, $"{list} has {count} rows");

    private static Point Row(AppDriver app, string list, int index) =>
        app.Find(list).FindAllDescendants(factory => factory.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem)).OrderBy(row => row.BoundingRectangle.Y).ElementAt(index).BoundingRectangle.Center();

    // MARK: Writing

    [TestMethod, TestCategory("Scaled")]
    [DataRow("Light", "en", "8 / 150 words")]
    [DataRow("Dark", "zh-Hans", "8 / 150 词")]
    public void EssaysAreKeptAsVersions(string theme, string language, string words)
    {
        using var app = Start(Native, theme, language);
        Open(app, "writing", "sample-w1");
        app.Find("essay");
        Assert.IsFalse(app.Find("submit").IsEnabled);
        app.ClickInto("essay");
        Keyboard.Type(Sentence);
        app.WaitForText("word-count", words);
        foreach (var id in new[] { "prompt", "essay", "word-count", "submit" }) app.AssertInside(id);
        app.Screenshot("draft");

        // A draft goes on where it was left.
        app.Click("close-activity");
        Open(app, "writing", "sample-w1");
        app.WaitUntil(() => app.Value("essay") == Sentence);
        app.Click("essay-history");
        app.Find("message-title");
        app.Screenshot("no-versions");

        // The shortcut also has to work inside the field, and doesn't add a line.
        app.ClickInto("essay");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.ENTER);
        app.Find("submit-progress");
        app.Screenshot("submit");
        app.Click("CloseButton");
        app.WaitUntilGone("submit-progress");
        Assert.AreEqual(Sentence, app.Value("essay"));
        app.Click("submit");
        app.Click("PrimaryButton");
        app.Find("essay-saved");
        Assert.IsTrue(app.Find("essay").Patterns.Value.Pattern.IsReadOnly.Value);
        WaitForRows(app, "essay-versions", 1);
        // The panel leaves less room for the line below the essay.
        Assert.IsFalse(app.Find("word-count").BoundingRectangle.IntersectsWith(app.Find("essay-saved").BoundingRectangle));
        app.AssertInside("restart-essay");
        app.Screenshot("finished");

        app.Click(Row(app, "essay-versions", 0));
        app.WaitUntil(() => app.Value("essay-text") == Sentence);
        app.Screenshot("version");
        app.Click("PrimaryButton");
        app.WaitUntil(() => Clipboard() == Sentence);
        app.Click("CloseButton");
        app.WaitUntilGone("essay-text");

        app.Click("revise-essay");
        app.WaitUntil(() => !app.Has("essay-saved"));
        app.WaitForFocus("essay");
        Assert.AreEqual(Sentence, app.Value("essay"));
        app.Click("close-activity");
        app.Click("sidebar-history");
        WaitForRows(app, "history", 2);
        app.Screenshot("history");
    }

    /// <summary>Windows doesn't close the windows at the end of a session. What was typed in the last second must not be lost.</summary>
    [TestMethod]
    public void EndOfTheSessionSavesTheEssay()
    {
        using (var app = Start())
        {
            Open(app, "writing", "sample-w1");
            app.ClickInto("essay");
            Keyboard.Type(Sentence);
            app.WaitForText("word-count", "8 / 150 words");
            Thread.Sleep(3000);
            Keyboard.Type(" Then");
            app.WaitForText("word-count", "9 / 150 words");
            app.EndSession();
        }
        using var next = Start();
        Open(next, "writing", "sample-w1");
        next.WaitForText("word-count", "9 / 150 words");
        Assert.AreEqual($"{Sentence} Then", next.Value("essay"));
    }

    private static string Clipboard()
    {
        // Only a thread of its own may use the clipboard in this way.
        var text = "";
        var thread = new Thread(() => text = System.Windows.Forms.Clipboard.GetText());
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return text;
    }

    [TestMethod, TestCategory("Scaled")]
    public void ExamStyleWritingCoversTheEssay()
    {
        using var app = Start(Computer);
        Open(app, "writing", "sample-w1");
        app.ClickInto("essay");
        Keyboard.Type("a");
        app.WaitForText("word-count", "Words: 1");
        app.Click("exam-options");
        app.Find("close-options");
        Assert.IsFalse(app.Has("essay"));
        Keyboard.Type("b");
        app.Click("close-options");
        app.WaitUntilGone("close-options");
        Thread.Sleep(300);
        Keyboard.Type("c");
        app.WaitUntil(() => app.Value("essay") == "ac");
        Keyboard.Type(" solar panel");
        app.WaitForText("word-count", "Words: 3");
        foreach (var id in new[] { "prompt", "essay", "word-count" }) app.AssertInside(id);
        app.Screenshot("essay");
        app.Click("submit");
        app.Find("confirm-submit");
        app.Screenshot("submission");
        app.Click("confirm-submit");
        // A finished essay is shown with the controls of Windows.
        app.Find("essay-saved");
        app.Screenshot("finished");
    }

    // MARK: Spelling and recall

    [TestMethod]
    [DataRow("Light", "en")]
    [DataRow("Dark", "zh-Hans")]
    public void MisspelledWordsComeUpAgain(string theme, string language)
    {
        using var app = Start(Native, theme, language);
        Open(app, "spelling", "sample-s1");
        app.WaitForFocus("spelling-field");
        app.Screenshot("question");
        // Enter checks, and Enter goes on. The cursor is always in the field.
        void Type(string word)
        {
            app.WaitUntil(() => app.Has("check-spelling") && app.Value("spelling-field").Length == 0);
            Thread.Sleep(300);
            Keyboard.Type(word);
            Keyboard.Type(VirtualKeyShort.ENTER);
            app.Find("spelling-result");
        }
        Type("cellar");
        app.Screenshot("correct");
        Keyboard.Type(VirtualKeyShort.ENTER);
        Type("tikcet");
        app.WaitForText("spelling-result", "ticket");
        app.Screenshot("wrong");

        // A misspelled word can be practised from the list, until it is right.
        app.Click("close-activity");
        app.Click("practise-misspelled");
        Type("ticket");
        Assert.AreNotEqual("ticket", app.Text("spelling-result"));
        app.Click("continue-spelling");
        app.Find("finish-spelling");
        app.Screenshot("finished");
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.WaitUntilGone("finish-spelling");
        app.Find("units");
        Assert.IsFalse(app.Has("practise-misspelled"));

        // A word whose answer was shown comes up again after the others.
        Open(app, "spelling", "sample-s1");
        // The cursor returns to the field when a button was used with the keyboard.
        app.WaitForFocus("spelling-field");
        Keyboard.Type(VirtualKeyShort.TAB);
        app.WaitForFocus("show-answer");
        Keyboard.Type(VirtualKeyShort.SPACE);
        app.WaitForText("spelling-result", "cellar");
        app.WaitForFocus("spelling-field");
        app.Click("continue-spelling");
        foreach (var word in new[] { "ticket", "guide", "cellar" })
        {
            Type(word);
            Keyboard.Type(VirtualKeyShort.ENTER);
        }
        app.Find("finish-spelling");
    }

    [TestMethod]
    [DataRow("Light", "en")]
    [DataRow("Dark", "zh-Hans")]
    public void RecallHidesOneLanguage(string theme, string language)
    {
        using var app = Start(Native, theme, language);
        Open(app, "recall", "sample-m1");
        app.Find("recall");
        Assert.IsFalse(app.Has("reveal"));
        app.Screenshot("both");
        app.Click("cover-English");
        app.WaitUntil(() => app.FindAll("reveal").Count == 2);
        Assert.IsFalse(app.HasText("Keepers recorded the weather by hand."));
        app.Click(app.FindAll("reveal")[0].BoundingRectangle.Center());
        app.WaitUntil(() => app.FindAll("reveal").Count == 1);
        app.Screenshot("english");
        // Another choice hides everything again.
        app.Click("cover-Chinese");
        app.WaitUntil(() => app.FindAll("reveal").Count == 2);
        app.WaitUntil(() => app.HasText("Keepers recorded the weather by hand."));
        // The next cover doesn't take the focus from the text.
        app.FindAll("reveal")[0].Focus();
        app.WaitForFocus("reveal");
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.WaitUntil(() => app.FindAll("reveal").Count == 1);
        app.WaitUntil(() => app.Focused != "reveal");
        app.Click("cover-None");
        app.WaitUntilGone("reveal");
    }

    // MARK: Mock exams

    [TestMethod, TestCategory("Scaled")]
    [DataRow(Native, "Light", "en")]
    [DataRow(Native, "Dark", "zh-Hans")]
    [DataRow(Computer, "Light", "en")]
    public void ListeningMockKeepsRunningAndCanBeLeft(string appearance, string theme, string language)
    {
        using var app = Start(appearance, theme, language);
        app.Click("sidebar-mock");
        app.Find("start-listening");
        app.Screenshot("papers");
        app.Click("start-listening");
        if (appearance == Computer) app.Click("start-audio");
        app.Find("mock-audio");
        Assert.IsFalse(app.Has("play-pause"), "a mock exam has no playback controls");
        app.Find("part-2");
        app.Screenshot("listening");
        Leave(app, appearance);
        app.Screenshot("leave");
        // The empty edges of a few Chinese characters differ too much to compare them.
        if (language == "en") app.AssertNotCut("PrimaryButton", "SecondaryButton", "CloseButton");
        app.Click("CloseButton");
        app.WaitUntilGone("PrimaryButton");
        Leave(app, appearance);
        app.Click("PrimaryButton");

        app.Click("sidebar-history");
        WaitForRows(app, "history", 1);
        var row = Rows(app, "history")[0];
        app.Screenshot("history");
        // It goes on from the history, and can be thrown away.
        app.DoubleClick(Row(app, "history", 0));
        if (appearance == Computer) app.Click("start-audio");
        app.Find("mock-audio");
        Leave(app, appearance);
        app.Click("SecondaryButton");
        app.WaitUntil(() => app.Has("message-title") && !app.Has("PrimaryButton"));
        Assert.IsNotEmpty(row);
    }

    private static void Leave(AppDriver app, string appearance)
    {
        if (appearance == Computer && !app.Has("close-options")) app.Click("exam-options");
        app.Click("close-activity");
        app.Find("PrimaryButton");
        Thread.Sleep(400);
    }

    [TestMethod]
    [DataRow(Native)]
    [DataRow(Computer)]
    public void WritingMockHasBothTasks(string appearance)
    {
        using var app = Start(appearance);
        app.Click("sidebar-mock");
        app.Click("start-writing");
        app.ClickInto("essay");
        Keyboard.Type(Sentence);
        app.WaitForText("word-count", text => text.Contains('8', StringComparison.Ordinal));
        Keyboard.Type(VirtualKeyShort.ENTER);
        Keyboard.Type("Two arrows");
        app.WaitForText("word-count", text => text.Contains("10", StringComparison.Ordinal));
        var second = appearance == Computer ? "part-2" : "task-2";
        app.Click(second);
        app.WaitUntil(() => app.Value("essay").Length == 0);
        app.ClickInto("essay");
        Keyboard.Type("Museums");
        app.Screenshot("second-task");
        app.Click(second.Replace('2', '1'));
        app.WaitUntil(() => app.Lines("essay") == $"{Sentence}\nTwo arrows");
        // Going on with a text must not drop its other paragraphs.
        app.ClickInto("essay");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.END);
        Keyboard.Type(" meet");
        app.WaitForText("word-count", text => text.Contains("11", StringComparison.Ordinal));
        app.Click(second);
        app.WaitUntil(() => app.Value("essay") == "Museums");
        app.Click(second.Replace('2', '1'));
        app.WaitUntil(() => app.Lines("essay") == $"{Sentence}\nTwo arrows meet");

        // The only ways out are submitting and throwing away.
        Leave(app, appearance);
        app.Screenshot("leave");
        app.AssertNotCut("PrimaryButton", "SecondaryButton", "CloseButton");
        app.Click("PrimaryButton");
        app.Click("sidebar-history");
        WaitForRows(app, "history", 2);
        List<string> essays = [];
        foreach (var index in new[] { 1, 0 })
        {
            app.DoubleClick(Row(app, "history", index));
            essays.Add(app.Lines("essay-text"));
            app.Click("CloseButton");
            app.WaitUntilGone("essay-text");
            // The dialog still takes clicks while it fades out.
            Thread.Sleep(400);
        }
        Assert.AreSequenceEqual(["Museums", $"{Sentence}\nTwo arrows meet"], essays.Order(StringComparer.Ordinal).ToList());

        // Deleting asks first.
        app.Click(Row(app, "history", 0));
        Keyboard.Type(VirtualKeyShort.DELETE);
        app.Find("PrimaryButton");
        app.Screenshot("delete");
        app.Click("CloseButton");
        app.WaitUntilGone("PrimaryButton");
        WaitForRows(app, "history", 2);
        Mouse.Click(Row(app, "history", 0), MouseButton.Right);
        app.Find("menu-delete");
        Thread.Sleep(400);
        app.Click("menu-delete");
        app.Click("PrimaryButton");
        WaitForRows(app, "history", 1);
    }

    [TestMethod]
    public void PartsOfAPaperCanBeChosen()
    {
        using var app = Start();
        app.Click("sidebar-mock");
        app.Click("choose-reading-1");
        app.Find("unit-choices");
        Thread.Sleep(400);
        app.Screenshot("choices");
        // Nothing was searched, so this doesn't choose anything.
        Keyboard.Type(VirtualKeyShort.ENTER);
        Thread.Sleep(300);
        Assert.IsTrue(app.Has("unit-choices"));
        Keyboard.Type("no such title");
        app.WaitUntil(() => app.Find("unit-choices").FindAllChildren(factory => factory.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem)).Length == 0);
        app.Find("unit-search").Patterns.Value.Pattern.SetValue("");
        app.Click("unit-sample-r1");
        app.WaitUntilGone("unit-choices");
        app.Click("start-reading");
        app.Find("passage");
        Assert.IsTrue(app.Has("part-3"));
    }

    // MARK: Mistakes

    [TestMethod]
    [DataRow("Light", "en")]
    [DataRow("Dark", "zh-Hans")]
    public void MistakesCanBeReviewedAndMastered(string theme, string language)
    {
        using var app = Start(Native, theme, language);
        foreach (var (section, unit) in new[] { ("listening", "sample-l1"), ("reading", "sample-r1") })
        {
            Open(app, section, unit);
            app.Find("questions");
            app.Click("submit");
            app.Click("PrimaryButton");
            app.Find("score");
            app.Click("close-activity");
        }
        app.Click("sidebar-mistakes");
        app.Find("mistakes");
        // The latest exercise comes first.
        var (reading, listening) = (app.Find("practise-again-sample-r1"), app.Find("practise-again-sample-l1"));
        Assert.IsLessThan(listening.BoundingRectangle.Y, reading.BoundingRectangle.Y);
        app.Screenshot("all");
        var all = Rows(app, "mistakes").Count;
        app.Click("mistakes-reading");
        app.WaitUntilGone("practise-again-sample-l1");
        var count = Rows(app, "mistakes").Count;
        Assert.IsLessThan(all, count);

        // Mastered questions disappear, and come back on request.
        Mouse.Click(Row(app, "mistakes", 0), MouseButton.Right);
        app.Find("menu-mastered");
        Thread.Sleep(400);
        app.Click("menu-mastered");
        WaitForRows(app, "mistakes", count - 1);
        app.Click("include-mastered");
        WaitForRows(app, "mistakes", count);
        app.Screenshot("mastered");

        app.DoubleClick(Row(app, "mistakes", 1));
        app.Find("explanations");
        app.Screenshot("explanation");
        app.Click("close-activity");
        app.Click("practise-again-sample-r1");
        app.Find("submit");
        Assert.IsTrue(app.Has("questions"));
    }
}
