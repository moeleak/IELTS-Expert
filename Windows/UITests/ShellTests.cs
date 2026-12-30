using System.Drawing;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using IELTSExpert.Core;
using IELTSExpert.Core.Tests;

namespace IELTSExpert.UITests;

/// <summary>The window around the exercises: question packs, the library, languages and settings.</summary>
[TestClass]
public class ShellTests
{
    private static readonly string Pack = Environment.GetEnvironmentVariable("PACK_PATH") ?? throw new InvalidOperationException("Set PACK_PATH to the sample pack");

    private readonly string support = Directory.CreateTempSubdirectory("ieltsexpert 记录-").FullName;

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void RemoveFiles() => Directory.Delete(support, recursive: true);

    private string[] Options(params string[] more) => ["-SupportDirectory", support, "-UpdateChecks", "NO", "-SilentAudio", "1", "-ExamAppearance", "native", .. more];

    private AppDriver OpenSample(string language = "en", string theme = "Light")
    {
        var app = new AppDriver(TestContext, Options("-PackPath", Pack, "-Language", language, "-Theme", theme));
        app.Find("sidebar-listening");
        return app;
    }

    private static double Y(AppDriver app, string id) => app.Find(id).BoundingRectangle.Y;

    [TestMethod, TestCategory("Scaled")]
    [DataRow("en", "Light", "Listening")]
    [DataRow("zh-Hans", "Dark", "听力")]
    public void EverySectionOpensInBothThemesAndLanguages(string language, string theme, string listening)
    {
        using var app = OpenSample(language, theme);
        app.WaitUntil(() => app.Find("sidebar-listening").Name == listening);
        foreach (var section in new[] { "listening", "reading", "writing", "intensive", "spelling", "recall", "mock", "history", "mistakes" })
        {
            app.Click($"sidebar-{section}");
            // Pages slide in.
            Thread.Sleep(900);
            app.Screenshot($"{language}-{section}");
        }
    }

    [TestMethod]
    public void ListSortsFiltersAndSearches()
    {
        using var app = OpenSample();
        app.Click("sidebar-reading");
        app.WaitForText("row-count", "3 sets");
        Assert.IsLessThan(Y(app, "unit-sample-r3"), Y(app, "unit-sample-r1"));
        app.Click("sort-title");
        app.Click("sort-title");
        app.WaitUntil(() => Y(app, "unit-sample-r3") < Y(app, "unit-sample-r1"));

        app.Click("search");
        Keyboard.Type("城市");
        app.WaitForText("row-count", "1 of 3 sets");
        // The results are still there after one of them.
        app.DoubleClick(app.Find("unit-sample-r2").BoundingRectangle.Center());
        app.Click("close-activity");
        app.WaitForText("row-count", "1 of 3 sets");
        app.Click("search");
        Keyboard.Type(VirtualKeyShort.END);
        Assert.IsTrue(app.Has("unit-sample-r2") && !app.Has("unit-sample-r1"));
        Keyboard.Type("x");
        app.WaitForText("message-title", "No Results for “城市x”");
        app.Screenshot("nothing-found");
        // Every section starts with its own list.
        app.Click("sidebar-listening");
        app.WaitForText("row-count", "4 sets");
        Assert.AreEqual("", app.Find("search").FindFirstDescendant(factory => factory.ByControlType(FlaUI.Core.Definitions.ControlType.Edit))!.AsTextBox().Text);

        app.Click("filter");
        app.ClickMenu("Part");
        app.ClickMenu("Part 3");
        app.WaitForText("row-count", "1 of 4 sets");
        // A screen reader selects the settings instead of clicking them. The list has to stay as it is.
        app.Find("settings").Patterns.SelectionItem.Pattern.Select();
        app.Find("settings-general");
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.F4);
        app.WaitUntilGone("settings-general");
        Assert.AreEqual("1 of 4 sets", app.Text("row-count"));
        Assert.IsTrue(app.IsSelected("sidebar-listening"));
        app.Click("filter");
        Thread.Sleep(400);
        app.Screenshot("filter");
        app.Click("clear-filters");
        app.WaitForText("row-count", "4 sets");
    }

    [TestMethod]
    public void StartStaysGrayWhileTheSectionChanges()
    {
        var animations = AppDriver.Animations;
        AppDriver.Animations = true;
        try
        {
            using var app = OpenSample();
            var place = app.Place("open-unit");
            // The page slides in from below.
            place.Inflate(4, 60);
            var log = new System.Text.StringBuilder().AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"animations before the test: {animations}");
            var most = 0;
            foreach (var section in new[] { "reading", "listening", "writing", "reading", "history" })
            {
                app.Click($"sidebar-{section}");
                var colors = AppDriver.Colors(place, TimeSpan.FromMilliseconds(700));
                log.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"{section}: {string.Join(", ", colors.Select(entry => $"{entry.Time} ms {entry.Points}"))}");
                most = Math.Max(most, colors.Max(entry => entry.Points));
            }
            app.Record("colors", log.ToString());
            // Nothing is selected in a new section, so the button is never blue.
            Assert.AreEqual(0, most, log.ToString());
        }
        finally { AppDriver.Animations = animations; }
    }

    [TestMethod]
    public void ExercisesOpenInEveryWay()
    {
        using var app = OpenSample();
        app.Click("unit-sample-l2");
        app.Click("open-unit");
        app.Find("close-activity");
        Assert.IsFalse(app.Has("sidebar-listening"));
        app.Screenshot("activity");
        app.Click("close-activity");

        // The list still has the selection and the keyboard.
        app.WaitUntil(() => app.Find("unit-sample-l2").Patterns.SelectionItem.Pattern.IsSelected.Value);
        Thread.Sleep(300);
        Keyboard.Type(VirtualKeyShort.DOWN);
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.WaitForText("screen-title", "Planning a Project");
        app.Click("close-activity");

        app.DoubleClick(app.Find("unit-sample-l1").BoundingRectangle.Center());
        app.Click("close-activity");
        Mouse.RightClick(app.Find("unit-sample-l4").BoundingRectangle.Center());
        app.Click("menu-intensive");
        app.Find("sentences");
    }

    [TestMethod]
    public void SidebarStaysHiddenAfterARestart()
    {
        using (var app = OpenSample())
        {
            var open = app.Find("units").BoundingRectangle.X;
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_S);
            app.WaitUntil(() => app.Find("units").BoundingRectangle.X < open - 100);
            app.Screenshot("hidden");
            app.Close();
        }
        using (var app = OpenSample()) app.WaitUntil(() => app.Find("units").BoundingRectangle.X < app.Window.BoundingRectangle.X + 150);
    }

    [TestMethod, TestCategory("Scaled")]
    public void WindowKeepsItsPlaceAndFillsTheScreen()
    {
        // In pixels of the screen.
        static int Scaled(int length) => length * DisplayScale.Current() / 100;
        Rectangle place;
        using (var app = OpenSample())
        {
            // Above the taskbar at 150% too, or the window would come back a little higher.
            app.Window.Patterns.Transform.Pattern.Move(200, 40);
            app.Window.Patterns.Transform.Pattern.Resize(Scaled(1000), Scaled(640));
            app.WaitUntil(() => app.Window.BoundingRectangle.Width == Scaled(1000));
            place = app.Window.BoundingRectangle;
            app.Screenshot("small");
            app.Window.Patterns.Transform.Pattern.Resize(300, 200);
            Assert.IsGreaterThanOrEqualTo(Scaled(900), app.Window.BoundingRectangle.Width);
            // The average accuracy makes room for the other columns.
            app.WaitUntilGone("sort-accuracy");
            app.AssertInside("sort-status");
            Thread.Sleep(300);
            app.Screenshot("smallest");
            // Every section is completely visible above the settings.
            var (listening, mistakes) = (app.Place("sidebar-listening"), app.Place("sidebar-mistakes"));
            // At 150%, the places are rounded to pixels.
            Assert.AreEqual(listening.Height, mistakes.Height, 1);
            Assert.IsLessThanOrEqualTo(app.Place("settings").Top, mistakes.Bottom);
            app.Window.Patterns.Transform.Pattern.Resize(place.Width, place.Height);
            Keyboard.Type(VirtualKeyShort.F11);
            app.WaitUntil(() => app.Window.BoundingRectangle.Width >= 1900);
            Thread.Sleep(500);
            app.Screenshot("full-screen");
            app.Click("leave-full-screen");
            app.WaitUntil(() => app.Window.BoundingRectangle.Width == place.Width);
            app.Close();
        }
        using (var app = OpenSample())
        {
            Assert.AreEqual(place, app.Window.BoundingRectangle);
            app.Close();
        }

        // After Windows was set to a bigger zoom, the window grows with its contents and stays above the taskbar.
        var file = Path.Combine(support, "Settings.json");
        var settings = JsonNode.Parse(File.ReadAllText(file))!;
        settings["WindowPlacement"] = $"800,300,1800,940,0,{96 * DisplayScale.Current() / 150}";
        File.WriteAllText(file, settings.ToJsonString());
        using (var app = OpenSample()) Assert.AreEqual(new Rectangle(420, 1080 - Scaled(48) - 960, 1500, 960), app.Window.BoundingRectangle);
    }

    // MARK: Question packs

    [TestMethod]
    public void QuestionPackIsChosenAtTheFirstStart()
    {
        // The address refuses connections.
        using var app = new AppDriver(TestContext, Options("-Language", "en", "-PackBaseURL", "http://127.0.0.1:9/"));
        app.Find("pack-file");
        app.Screenshot("chooser");
        app.Click("pack-online");
        app.WaitForText("message-title", "Can’t Open Question Pack");
        app.Screenshot("failure");
        app.Click("pack-file");
        Thread.Sleep(2000);
        app.Screenshot("picker");
        Keyboard.Type(Pack);
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.Find("sidebar-listening");

        // The settings say why another file can't be used, instead of the window behind them.
        var damaged = Path.Combine(support, "damaged.ieltspack");
        File.WriteAllText(damaged, "This is not a question pack.");
        app.Click("settings");
        app.Click("settings-questionpack");
        app.Click("choose-pack");
        Thread.Sleep(2000);
        Keyboard.Type(damaged);
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.WaitForText("dialog-message", text => text.Contains("damaged.ieltspack", StringComparison.Ordinal));
        app.Screenshot("damaged");
        app.Click("CloseButton");
        app.WaitUntilGone("dialog-message");
        app.Find("sidebar-listening");
    }

    /// <summary>Puts the sample pack into the folder of the test server as the latest version.</summary>
    private static void Publish(string bucket, string version, string minimumAppVersion = "1.0.0")
    {
        File.Copy(Pack, Path.Combine(bucket, $"sample-{version}.ieltspack"), overwrite: true);
        File.WriteAllText(Path.Combine(bucket, "latest.json"), $$"""{"packID":"ielts-expert.sample","version":"{{version}}","file":"sample-{{version}}.ieltspack","size":{{new FileInfo(Pack).Length}},"minimumAppVersion":"{{minimumAppVersion}}"}""");
    }

    /// <summary>Over a slow connection, the text of a task is there before its picture.</summary>
    [TestMethod]
    [DataRow("native")]
    [DataRow("computer")]
    public async Task PicturesAreLoadedBesideTheText(string appearance)
    {
        var bucket = Directory.CreateDirectory(Path.Combine(support, "bucket")).FullName;
        Publish(bucket, "1.0");
        using var server = new RangeServer(bucket);
        using var app = new AppDriver(TestContext, Options("-Language", "en", "-ExamAppearance", appearance, "-PackBaseURL", server.Base.ToString()));
        app.Click("pack-online");
        app.Click("sidebar-writing");
        var task = app.Find("unit-sample-w1").BoundingRectangle.Center();
        await server.FailAsync("slow");
        app.DoubleClick(task);
        app.Find("prompt");
        var ring = app.Find("image-loading").BoundingRectangle;
        // The ring begins as a dot.
        Thread.Sleep(600);
        app.Screenshot($"{appearance}-loading");
        Assert.AreEqual(ring.Width, ring.Height, "The ring is round");
        Assert.AreEqual(app.Find("prompt/0").BoundingRectangle.Center().X, ring.Center().X, 24, "The ring is in the middle of the text");
        app.Find("question-image");
        app.Screenshot($"{appearance}-loaded");
        // The picture of a writing task is large enough.
        app.Click("question-image");
        Thread.Sleep(500);
        Assert.IsFalse(app.Has("zoom"));
        Assert.IsFalse(app.Has("image-loading"));
    }

    [TestMethod]
    public void OnlinePackIsDownloadedBitByBitAndCompletely()
    {
        var bucket = Directory.CreateDirectory(Path.Combine(support, "bucket")).FullName;
        Publish(bucket, "1.0");
        using var server = new RangeServer(bucket);
        using var app = new AppDriver(TestContext, Options("-Language", "en", "-PackBaseURL", server.Base.ToString()));
        app.Click("pack-online");
        app.DoubleClick(app.Find("unit-sample-l1").BoundingRectangle.Center());
        app.Click("close-activity");
        Thread.Sleep(500);
        app.Screenshot("one-downloaded");

        app.Click("settings");
        app.Click("settings-questionpack");
        app.Screenshot("settings");
        app.Click("download-everything");
        app.WaitUntil(() => app.HasText("Everything, available offline"));
        app.Screenshot("everything");
        app.Click("clear-downloads");
        app.Find("dialog-message");
        app.Screenshot("clear");
        app.ClickButton("Clear");
        app.WaitUntil(() => app.Has("download-everything"));
    }

    [TestMethod]
    public void UpdatesAreOfferedAndInstalled()
    {
        var bucket = Directory.CreateDirectory(Path.Combine(support, "bucket")).FullName;
        Publish(bucket, "1.0");
        using var server = new RangeServer(bucket);
        using var app = new AppDriver(TestContext, Options("-Language", "en", "-PackBaseURL", server.Base.ToString(), "-ReleaseEndpoint", new Uri(server.Base, "release.json").ToString()));
        app.Click("pack-online");
        var first = app.Place("sidebar-listening");
        Assert.IsFalse(app.Has("update-banner"));

        // Nothing is published yet.
        app.Click("settings");
        app.Click("check-updates");
        app.WaitUntil(() => app.HasText("You’re Up to Date"));
        app.WaitForFocus("check-updates");
        app.Screenshot("none");

        Publish(bucket, "1.1", minimumAppVersion: "99.0.0");
        File.WriteAllText(Path.Combine(bucket, "release.json"), $$"""
            {"tag_name":"v99.0.0","draft":false,"prerelease":false,"body":"## News\n\n- **More** exercises\n- See the [guide](https://example.org)\n\n## Download\n\nHidden",
             "assets":[{"name":"IELTS-Expert-99.0.0-Setup.exe","size":1,"browser_download_url":"https://github.com/{{BuildInfo.Repository}}/releases/download/v99.0.0/IELTS-Expert-99.0.0-Setup.exe"}]}
            """);
        app.Click("check-updates");
        app.WaitForText("app-update", "IELTS Expert 99.0.0");
        app.Find("manual-update");
        Assert.IsFalse(app.Has("download-update"), "A preview must never install a production release.");
        app.WaitForText("pack-update", "Question Pack 1.1");
        Assert.IsTrue(app.HasText("This pack needs version 99.0.0 of the app or later. Update the app first."));
        Assert.IsFalse(app.Has("update-pack"));
        Thread.Sleep(300);
        app.Screenshot("settings");
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.F4);
        app.WaitUntilGone("check-updates");

        app.Click("update-banner");
        Assert.AreEqual(first, app.Place("sidebar-listening"), "The sidebar stays where it is");
        app.WaitUntil(() => app.Text("update-notes").Contains("• More exercises", StringComparison.Ordinal));
        Assert.DoesNotContain("Hidden", app.Text("update-notes"));
        Thread.Sleep(300);
        app.Screenshot("banner");
        app.Click("skip-update");
        app.WaitUntilGone("app-update");
        app.Find("pack-update");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.WaitUntilGone("pack-update");

        Publish(bucket, "1.2");
        File.Delete(Path.Combine(bucket, "release.json"));
        app.Click("settings");
        app.Click("check-updates");
        app.WaitForText("pack-update", "Question Pack 1.2");
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.F4);
        app.WaitUntilGone("check-updates");
        app.Click("update-banner");
        Thread.Sleep(300);
        app.Screenshot("pack");
        app.Click("update-pack");
        app.WaitUntilGone("update-pack");
        app.WaitUntilGone("update-banner");
        Assert.AreEqual(first, app.Place("sidebar-listening"), "The sidebar stays where it is");
        Assert.IsTrue(Directory.EnumerateFiles(Path.Combine(support, "Packs")).All(file => !Path.GetFileName(file).StartsWith("sample-1.0", StringComparison.Ordinal)));
        app.DoubleClick(app.Find("unit-sample-l1").BoundingRectangle.Center());
        app.Find("close-activity");
    }

    [TestMethod]
    public void SecondCopyPassesItsFileToTheFirst()
    {
        using var app = new AppDriver(TestContext, Options("-Language", "en"));
        app.Find("pack-file");
        Assert.AreEqual(0, AppDriver.Run([.. Options(), Pack]));
        app.Find("sidebar-listening");
    }

    // MARK: Settings

    [TestMethod]
    public void LanguageChangesAfterARestart()
    {
        using var english = new AppDriver(TestContext, Options("-PackPath", Pack));
        english.WaitUntil(() => english.Find("sidebar-reading").Name == "Reading");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.OEM_COMMA);
        english.Find("language").AsComboBox().Select("简体中文");
        english.Find("restart");
        english.Screenshot("settings");
        english.Click("restart");
        using var chinese = english.Relaunched();
        chinese.WaitUntil(() => chinese.Find("sidebar-reading").Name == "阅读");
        chinese.Click("settings");
        chinese.Find("language");
        Thread.Sleep(400);
        chinese.Screenshot("chinese-settings");
    }

    /// <summary>The settings of the exam style, and an exercise in the other one.</summary>
    [TestMethod, TestCategory("Scaled")]
    public void AppearanceIsChosenInTheSettings()
    {
        using var app = OpenSample();
        // The settings are at the bottom of the sidebar.
        var (settings, last, window) = (app.Find("settings").BoundingRectangle, app.Find("sidebar-mistakes").BoundingRectangle, app.Window.BoundingRectangle);
        Assert.AreEqual(last.Left, settings.Left, 2);
        Assert.AreEqual(window.Bottom, settings.Bottom, 24);
        app.Click("settings");
        app.Click("settings-appearance");
        Assert.IsTrue(app.IsSelected("appearance-native"));
        app.Click("appearance-computer");
        app.Find("exam-contrast").AsComboBox().Select("White on Black");
        app.Find("exam-text-size").AsComboBox().Select("Large");
        Thread.Sleep(400);
        app.Screenshot("computer");
        app.Click("appearance-native");
        app.WaitUntilGone("exam-contrast");
        app.Find("native-text-size").AsSlider().Value = 18;
        Thread.Sleep(400);
        app.Screenshot("native");
        app.Click("appearance-computer");
        app.WaitUntil(() => app.Find("exam-contrast").AsComboBox().SelectedItem?.Text == "White on Black");
        app.Click("appearance-native");
        app.WaitUntilGone("exam-contrast");
        // Closes the settings.
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.F4);
        app.WaitUntilGone("appearance-native");

        app.Click("sidebar-reading");
        app.DoubleClick(app.Find("unit-sample-r1").BoundingRectangle.Center());
        app.Find("flag");
        Assert.IsFalse(app.Has("exam-options"));
        // An exercise has no sidebar, so the button is next to those of the window, at every display scale and also after the full screen. A click must not move the window instead.
        void OpensSettings()
        {
            Assert.AreEqual(app.Find("Minimize").BoundingRectangle.Left, app.Place("settings").Right, 12);
            app.Click("settings");
            app.Find("settings-appearance");
            Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.F4);
            app.WaitUntilGone("settings-appearance");
        }
        OpensSettings();
        app.Screenshot("exercise");
        // The clock goes on while the window is minimized.
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Minimized);
        Thread.Sleep(2500);
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
        Thread.Sleep(1000);
        OpensSettings();
        var height = app.Find("Minimize").BoundingRectangle.Height;
        Keyboard.Type(VirtualKeyShort.F11);
        Thread.Sleep(1000);
        app.Screenshot("full-screen");
        Keyboard.Type(VirtualKeyShort.F11);
        Thread.Sleep(1000);
        OpensSettings();
        Assert.AreEqual(height, app.Find("Minimize").BoundingRectangle.Height);
        app.Screenshot("window-again");
        // The buttons of the exercise are where the title bar was, and they take clicks.
        Keyboard.Type(VirtualKeyShort.F11);
        Thread.Sleep(1000);
        app.Click("close-activity");
        app.Find("unit-sample-r1");
        // The title bar comes back with the list, and so do its clicks.
        var sidebar = app.Place("units").X;
        app.Click("PART_PaneToggleButton");
        app.WaitUntil(() => app.Find("units").BoundingRectangle.X < sidebar - 100);
        app.Click("search");
        app.WaitForFocus("TextBox");
        Thread.Sleep(150);
        Keyboard.Type("城市");
        app.WaitForText("row-count", "1 of 3 sets");
        app.Screenshot("full-screen-list");
        app.Click("leave-full-screen");
        app.WaitUntilGone("leave-full-screen");
    }

    [TestMethod]
    public void DamagedRecordsAreNeverReplaced()
    {
        var file = Path.Combine(support, "Records.sqlite");
        File.WriteAllText(file, "These are not records, but they could be important to somebody.");
        using (var app = new AppDriver(TestContext, Options("-PackPath", Pack, "-Language", "en")))
        {
            app.WaitForText("message-title", "Can’t Open Your Records");
            app.Screenshot("message");
            app.Close();
        }
        Assert.AreEqual("These are not records, but they could be important to somebody.", File.ReadAllText(file));
    }
}
