using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

[assembly: DoNotParallelize]

namespace IELTSExpert.UITests;

/// <summary>Checks the parts of WinUI whose behaviour isn't documented. The real screens replace these pages later.</summary>
[TestClass]
public class ExperimentTests
{
    public TestContext TestContext { get; set; } = null!;

    private AppDriver OpenText(int style)
    {
        var app = new AppDriver(TestContext, "-Page", "Text", "-Style", $"{style}");
        app.WaitForText("experiment-status", text => text.Contains("appeared", StringComparison.Ordinal));
        TestContext.WriteLine(app.Text("experiment-status"));
        app.Screenshot("start");
        return app;
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void SelectionAcrossABlankKeepsItsPlace(int style)
    {
        using var app = OpenText(style);
        app.Drag(app.Words("text-0", "library").Start(), app.Words("text-0", "lent").End());
        TestContext.WriteLine(app.Text("experiment-trace"));
        app.Find("annotate-note");
        app.Screenshot($"popover-{style}");
        app.Click("annotate-highlight");
        app.WaitForText("experiment-log", "highlight 4+28 “library opened in ____ and lent” ");
        app.WaitUntilGone("annotate-highlight");
        app.Screenshot($"highlight-{style}");
    }

    [TestMethod]
    public void SelectionBackwardsAndInTheSecondLine()
    {
        using var app = OpenText(0);
        app.Drag(app.Words("text-1", "expected").End(), app.Words("text-1", "nobody").Start());
        app.Find("annotate-note");
        app.Screenshot("above");
        app.Click("annotate-note");
        app.WaitForText("experiment-log", text => text.StartsWith("note ", StringComparison.Ordinal) && text.Contains("“nobody had expected”", StringComparison.Ordinal));
        // A click on the note opens it in the panel of the exam style.
        app.Click(app.Words("text-1", "nobody").Center());
        app.WaitForText("experiment-log", text => text.StartsWith("opened", StringComparison.Ordinal));
    }

    [TestMethod]
    public void DoubleClickSelectsAWordAndClickFindsItsHighlight()
    {
        using var app = OpenText(0);
        app.DoubleClick(app.Words("text-0", "opened").Center());
        app.Click("annotate-highlight");
        app.WaitForText("experiment-log", text => text.StartsWith("highlight 12+", StringComparison.Ordinal) && text.Contains("opened", StringComparison.Ordinal));
        Thread.Sleep(600);
        app.Click(app.Words("text-0", "opened").Center());
        app.Click("annotate-delete");
        app.WaitForText("experiment-log", "0 marks in text-0");
    }

    [TestMethod]
    public void ClickThatClosesThePopoverStillCounts()
    {
        using var app = OpenText(0);
        app.Drag(app.Words("text-0", "library").Start(), app.Words("text-0", "opened").End());
        app.Find("annotate-note");
        app.Click("blank-3");
        app.WaitForText("experiment-log", "focus 3");
        app.WaitUntilGone("annotate-note");
    }

    [TestMethod]
    public void PopoverFollowsTheTextAndClosesWithEscape()
    {
        using var app = OpenText(0);
        app.Drag(app.Words("text-1", "library").Start(), app.Words("text-1", "opened").End());
        var before = app.Find("annotate-note").BoundingRectangle;
        Mouse.Scroll(-1);
        Thread.Sleep(500);
        var after = app.Find("annotate-note").BoundingRectangle;
        app.Screenshot("scrolled");
        Assert.IsLessThan(before.Y, after.Y);
        Keyboard.Press(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("annotate-note");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void TabGoesFromBlankToBlank(int style)
    {
        using var app = OpenText(style);
        app.Click("blank-1");
        app.WaitForText("experiment-log", "focus 1");
        Keyboard.Type("museum");
        Keyboard.Press(VirtualKeyShort.TAB);
        app.WaitForText("experiment-log", "focus 3");
        app.Screenshot($"typed-{style}");
        Assert.AreEqual("museum", app.Find("blank-1").Patterns.Value.Pattern.Value.Value);
    }

    [TestMethod]
    public void OptionsMoveIntoGapsAndBetweenThem()
    {
        using var app = OpenText(0);
        app.Drag(app.Find("chip-1").BoundingRectangle.Center(), app.Find("slot-2").BoundingRectangle.Center());
        app.WaitForText("experiment-log", "dropped two reading rooms on 2");
        app.Drag(app.Find("slot-2").BoundingRectangle.Center(), app.Find("slot-4").BoundingRectangle.Center());
        app.WaitForText("experiment-log", "dropped two reading rooms on 4");
        app.Screenshot("dropped");
        app.Click("chip-0");
        app.WaitForText("experiment-log", "picked a printing press");
        app.Click("slot-2");
        app.WaitForText("experiment-log", "tapped 2");
    }

    [TestMethod]
    public void TextOfAnOptionCanBeClickedAndSelected()
    {
        using var app = OpenText(0);
        app.Click(app.Words("experiment-option", "clicked").Center());
        app.WaitForText("experiment-log", "clicked 1");
        Thread.Sleep(600);
        app.Drag(app.Words("experiment-option", "clicked").Start(), app.Words("experiment-option", "option").End());
        app.Click("annotate-highlight");
        app.WaitForText("experiment-log", text => text.EndsWith("“clicked like an option” ", StringComparison.Ordinal));
        app.Click(app.Words("experiment-option", "clicked").Center());
        app.WaitForText("experiment-log", "clicked 2");
    }

    [TestMethod]
    public void NotesAreWrittenInAFlyout()
    {
        using var app = OpenText(2);
        app.Drag(app.Words("text-0", "library").Start(), app.Words("text-0", "opened").End());
        app.Click("annotate-note");
        app.Find("note-field");
        Thread.Sleep(300);
        Keyboard.Type("when?");
        app.Screenshot("note");
        app.Click("note-save");
        app.WaitForText("experiment-log", "note 4+14 “library opened” when?");
        app.WaitUntilGone("note-field");
        app.Screenshot("saved");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void ScrollingIsMeasured(int style)
    {
        using var app = OpenText(style);
        app.Click("experiment-scroll");
        app.WaitForText("experiment-log", text => text.StartsWith("scrolled", StringComparison.Ordinal));
        TestContext.WriteLine(app.Text("experiment-log"));
        app.Screenshot($"end-{style}");
    }

    [TestMethod]
    public void LineHeightsAreMeasured()
    {
        using var app = new AppDriver(TestContext, "-Page", "Layout");
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Maximized);
        app.WaitForText("experiment-log", text => text.EndsWith("end", StringComparison.Ordinal));
        TestContext.WriteLine(app.Text("experiment-log"));
        app.Screenshot("layout");
    }

    /// <summary>The machines of GitHub have no sound output, so this shows what happens without one.</summary>
    [TestMethod]
    public void SoundPageStaysOpenWithoutASoundDevice()
    {
        using var app = new AppDriver(TestContext, "-Page", "Audio");
        app.WaitForText("experiment-status", text => text.EndsWith("/ 8.00 s", StringComparison.Ordinal));
        app.Click("play-part");
        Thread.Sleep(4000);
        TestContext.WriteLine($"{app.Text("experiment-status")}; {app.Text("experiment-log")}");
        app.Screenshot("sound");
    }
}
