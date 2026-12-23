using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;

namespace IELTSExpert.UITests;

/// <summary>Intensive listening: from sentence to sentence, word by word, and as a dictation.</summary>
[TestClass]
public class IntensiveTests
{
    private const string Unit = "sample-l1";
    private static readonly string Pack = Environment.GetEnvironmentVariable("PACK_PATH") ?? throw new InvalidOperationException("Set PACK_PATH to the sample pack");
    private static IReadOnlyList<TranscriptSentence> sentences = [];

    private readonly string support = Directory.CreateTempSubdirectory("ieltsexpert-").FullName;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static async Task ReadPack(TestContext context)
    {
        using var reader = await PackReader.OpenAsync(Pack, context.CancellationToken);
        sentences = [.. (await reader.TranscriptAsync(Unit, context.CancellationToken)).Sentences];
    }

    [TestCleanup]
    public void RemoveFiles() => Directory.Delete(support, recursive: true);

    private AppDriver Open(string theme = "Light", string language = "en")
    {
        var app = new AppDriver(TestContext, "-SupportDirectory", support, "-UpdateChecks", "NO", "-SilentAudio", "1", "-PackPath", Pack, "-Language", language, "-Theme", theme);
        app.Click("sidebar-intensive");
        app.DoubleClick(app.Find($"unit-{Unit}").BoundingRectangle.Center());
        app.Find("sentences");
        return app;
    }

    [TestMethod, TestCategory("Scaled")]
    public void SentencesArePlayedAndRepeated()
    {
        using var app = Open();
        const string current = "Current sentence";
        app.WaitForStatus("play-0", current);
        app.AssertInMiddle("play-0", "sentence-0");
        app.Screenshot("start");
        app.Click("play-2");
        app.WaitForStatus("play-2", current);
        app.WaitForText("play-pause", "Pause");
        app.Click("previous-sentence");
        app.WaitForStatus("play-1", current);
        Assert.AreEqual("", app.Status("play-2"));

        // Looping stays in the sentence, which is less than two seconds long.
        app.Click("loop");
        Thread.Sleep(4000);
        Assert.AreEqual(current, app.Status("play-1"));
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.DOWN);
        app.WaitForStatus("play-2", current);
        app.Screenshot("loop");
        app.Click("loop");
        app.WaitForStatus("play-3", current);

        // The arrow keys go through the sentences without playing them.
        app.Click("play-0");
        app.WaitForStatus("play-0", current);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_P);
        app.WaitForText("play-pause", "Play");
        Keyboard.Type(VirtualKeyShort.DOWN);
        Keyboard.Type(VirtualKeyShort.DOWN);
        app.WaitUntil(() => app.Find("play-2").Properties.HasKeyboardFocus.Value);
        Assert.AreEqual(current, app.Status("play-0"));
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.WaitForStatus("play-2", current);

        // The list of speeds would open with the same keys.
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_P);
        app.WaitForText("play-pause", "Play");
        app.Click("speed");
        Thread.Sleep(400);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitForFocus("speed");
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.UP);
        app.WaitForStatus("play-1", current);
    }

    [TestMethod]
    public void WordsAreMarkedAndPlayed()
    {
        using var app = Open();
        app.Click("play-1");
        app.WaitForText("play-pause", "Pause");
        app.Click("play-pause");
        app.WaitForText("play-pause", "Play");
        // Only the current sentence plays from the word that was clicked.
        var position = app.Find("audio-position").Patterns.RangeValue.Pattern;
        var words = sentences[1].Words;
        app.Click(app.Words("sentence-1", words[^1].Text).Center());
        app.WaitForText("play-pause", "Pause");
        app.Click("play-pause");
        app.WaitForText("play-pause", "Play");
        Assert.IsGreaterThanOrEqualTo(words[^1].Start / 1000.0 - 0.01, position.Value.Value);
        app.Screenshot("word");
        app.Click(app.Words("sentence-3", sentences[3].Words[^1].Text).Center());
        app.WaitForStatus("play-3", "Current sentence");
        app.Click("play-pause");
        app.WaitForText("play-pause", "Play");
        Assert.IsLessThan(sentences[3].Words[^1].Start / 1000.0, position.Value.Value);
    }

    [TestMethod]
    [DataRow("en", "Light")]
    [DataRow("zh-Hans", "Dark")]
    public void DictationComparesWhatWasTyped(string language, string theme)
    {
        using var app = Open(theme, language);
        app.Click("dictation");
        Assert.IsFalse(app.Find("loop").IsEnabled);
        Assert.IsFalse(app.HasText(sentences[1].Text), "the text is hidden");
        app.Find("dictation-field");
        app.Screenshot("field");

        // The cursor is in the field, and moves to the one of the next sentence.
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.DOWN);
        app.WaitUntil(() => Math.Abs(app.Find("dictation-field").BoundingRectangle.Center().Y - app.Find("play-1").BoundingRectangle.Center().Y) < 10);
        Thread.Sleep(300);
        var words = sentences[1].Words;
        Keyboard.Type(string.Join(' ', words.Skip(1).Select(word => word.Text.ToLowerInvariant())) + " again");
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.WaitForText("dictation-result", text => text.Contains($"{words.Count - 1} / {words.Count}", StringComparison.Ordinal));
        Assert.IsFalse(app.Has("dictation-field"));
        app.Screenshot("result");

        // Writing it again starts with what was typed.
        app.Click("dictation-retry");
        app.WaitUntil(() => app.Value("dictation-field").EndsWith(" again", StringComparison.Ordinal));
        // The cursor stays where it is in another text size.
        Thread.Sleep(300);
        Keyboard.Type(VirtualKeyShort.HOME);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.OEM_PLUS);
        Thread.Sleep(300);
        Keyboard.Type("x");
        app.WaitUntil(() => app.Value("dictation-field").StartsWith('x'));
        app.Click("dictation");
        app.WaitUntilGone("dictation-field");
        Assert.IsTrue(app.Find("loop").IsEnabled);
    }

    [TestMethod, TestCategory("Scaled")]
    public void ScreenFitsASmallWindowAndLargeText()
    {
        using var app = Open();
        app.Window.Patterns.Transform.Pattern.Resize(300, 200);
        for (var step = 0; step < 8; step++) Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.OEM_PLUS);
        Thread.Sleep(500);
        app.Screenshot("small");
        var window = app.Window.BoundingRectangle;
        foreach (var id in new[] { "previous-sentence", "dictation", "speed", "play-0" }) Assert.IsTrue(window.Contains(app.Find(id).BoundingRectangle), id);
        app.Click("close-activity");
        app.Find("sidebar-intensive");
    }
}
