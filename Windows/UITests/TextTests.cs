using System.Drawing;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

[assembly: DoNotParallelize]

namespace IELTSExpert.UITests;

/// <summary>Annotatable text with blanks and gaps on a page of its own, where every place is known. It relies on parts of WinUI whose behaviour isn't documented.</summary>
[TestClass]
public class TextTests
{
    public TestContext TestContext { get; set; } = null!;

    private AppDriver OpenText(int style)
    {
        var app = new AppDriver(TestContext, "-Page", "Text", "-Style", $"{style}");
        app.WaitForText("page-status", text => text.Contains("appeared", StringComparison.Ordinal));
        TestContext.WriteLine(app.Text("page-status"));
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
        TestContext.WriteLine(app.Text("page-trace"));
        app.Find("annotate-note");
        app.Screenshot($"popover-{style}");
        app.Click("annotate-highlight");
        app.WaitForText("page-log", "highlight 4+28 “library opened in ____ and lent” ");
        app.WaitUntilGone("annotate-highlight");
        app.Screenshot($"highlight-{style}");
    }

    [TestMethod, TestCategory("Scaled")]
    public void SelectionBackwardsAndInTheSecondLine()
    {
        using var app = OpenText(0);
        app.Drag(app.Words("text-1", "expected").End(), app.Words("text-1", "nobody").Start());
        Assert.IsGreaterThanOrEqualTo(app.Words("text-1", "nobody").Bottom, app.Find("annotate-note").BoundingRectangle.Top, "The popover is below the text");
        app.Screenshot("backwards");
        app.Click("annotate-note");
        app.WaitForText("page-log", text => text.StartsWith("note ", StringComparison.Ordinal) && text.Contains("“nobody had expected”", StringComparison.Ordinal));
        // A click on the note opens it in the panel of the exam style.
        app.Click(app.Words("text-1", "nobody").Center());
        app.WaitForText("page-log", text => text.StartsWith("opened", StringComparison.Ordinal));
    }

    [TestMethod]
    public void DoubleClickSelectsAWordAndClickFindsItsHighlight()
    {
        using var app = OpenText(0);
        app.DoubleClick(app.Words("text-0", "opened").Center());
        app.Click("annotate-highlight");
        app.WaitForText("page-log", text => text.StartsWith("highlight 12+", StringComparison.Ordinal) && text.Contains("opened", StringComparison.Ordinal));
        Thread.Sleep(600);
        app.Click(app.Words("text-0", "opened").Center());
        app.Click("annotate-delete");
        app.WaitForText("page-log", "0 marks in text-0");
    }

    [TestMethod]
    public void ClickThatClosesThePopoverStillCounts()
    {
        using var app = OpenText(0);
        app.Drag(app.Words("text-0", "library").Start(), app.Words("text-0", "opened").End());
        app.Find("annotate-note");
        app.Click("blank-3");
        app.WaitForText("page-log", "focus 3");
        app.WaitUntilGone("annotate-note");
    }

    [TestMethod, TestCategory("Scaled")]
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
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("annotate-note");
    }

    /// <summary>The control for text fills the whole width, but only its words have the cursor for text.</summary>
    [TestMethod, TestCategory("Scaled")]
    [DataRow(0)]
    [DataRow(2)]
    public void OnlyWordsHaveTheCursorForText(int style)
    {
        using var app = OpenText(style);
        var last = app.Words("page-option", "selected");
        // An option can be clicked everywhere, so the pointer is the same everywhere.
        Assert.AreEqual("Arrow", app.CursorAt(last.Center()));
        Assert.AreEqual("Arrow", app.CursorAt(new Point(last.Right + 50, last.Center().Y)));
        Assert.AreEqual("IBeam", app.CursorAt(app.Words("text-0", "library").Center()));
        Assert.AreEqual("IBeam", app.CursorAt(app.Words("text-0", "opened").Center()));
        // Just above a gap there is still room of the same line, but no letter. In the exam style, there are words of the line before.
        var slot = app.Place("slot-2");
        if (style == 2) Assert.AreEqual("Arrow", app.CursorAt(new Point(slot.X + slot.Width / 2, slot.Top - 3)));
        // The last word of the first part is on a short line.
        var (text, end) = (app.Find("text-0").BoundingRectangle, app.Words("text-0", "Sundays"));
        var empty = new Point(end.Right + 50, end.Center().Y);
        Assert.IsTrue(text.Contains(empty));
        Assert.AreEqual("Arrow", app.CursorAt(empty));
        // From a word to a control inside the text, which has no cursor of its own.
        Assert.AreEqual("IBeam", app.CursorAt(app.Words("text-0", "bought").Center()));
        Assert.AreEqual("Arrow", app.CursorAt(app.Find("slot-2").BoundingRectangle.Center()));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void TabGoesFromBlankToBlank(int style)
    {
        using var app = OpenText(style);
        app.Click("blank-1");
        app.WaitForText("page-log", "focus 1");
        Keyboard.Type("museum");
        Keyboard.Type(VirtualKeyShort.TAB);
        app.WaitForText("page-log", "focus 3");
        app.Screenshot($"typed-{style}");
        Assert.AreEqual("museum", app.Find("blank-1").Patterns.Value.Pattern.Value.Value);
    }

    [TestMethod]
    public void OptionsMoveIntoGapsAndBetweenThem()
    {
        using var app = OpenText(0);
        app.Drag(app.Find("chip-1").BoundingRectangle.Center(), app.Find("slot-2").BoundingRectangle.Center());
        app.WaitForText("page-log", "dropped two reading rooms on 2");
        app.Drag(app.Find("slot-2").BoundingRectangle.Center(), app.Find("slot-4").BoundingRectangle.Center());
        app.WaitForText("page-log", "dropped two reading rooms on 4");
        app.Screenshot("dropped");
        app.Click("chip-0");
        app.WaitForText("page-log", "picked a printing press");
        app.Click("slot-2");
        app.WaitForText("page-log", "tapped 2");
    }

    [TestMethod]
    public void TextOfAnOptionCanBeClickedAndSelected()
    {
        using var app = OpenText(0);
        app.Click(app.Words("page-option", "clicked").Center());
        app.WaitForText("page-log", "clicked 1");
        Thread.Sleep(600);
        app.Drag(app.Words("page-option", "clicked").Start(), app.Words("page-option", "option").End());
        app.Click("annotate-highlight");
        app.WaitForText("page-log", text => text.EndsWith("“clicked like an option” ", StringComparison.Ordinal));
        app.Click(app.Words("page-option", "clicked").Center());
        app.WaitForText("page-log", "clicked 2");
    }

    [TestMethod, TestCategory("Scaled")]
    public void NotesAreWrittenInAFlyout()
    {
        using var app = OpenText(2);
        app.Drag(app.Words("text-0", "library").Start(), app.Words("text-0", "opened").End());
        app.Click("annotate-note");
        app.Find("note-field");
        Thread.Sleep(300);
        // The flyout has a window of its own.
        Assert.AreEqual("IBeam", app.CursorAt(app.Find("note-field").BoundingRectangle.Center()));
        Assert.AreEqual("Arrow", app.CursorAt(app.Find("note-save").BoundingRectangle.Center()));
        Keyboard.Type("when?");
        app.Screenshot("note");
        app.Click("note-save");
        app.WaitForText("page-log", "note 4+14 “library opened” when?");
        app.WaitUntilGone("note-field");
        app.Screenshot("saved");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void ScrollingIsMeasured(int style)
    {
        using var app = OpenText(style);
        app.Click("page-scroll");
        app.WaitForText("page-log", text => text.StartsWith("scrolled", StringComparison.Ordinal));
        TestContext.WriteLine(app.Text("page-log"));
        app.Screenshot($"end-{style}");
    }
}
