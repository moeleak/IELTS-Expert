
namespace IELTSExpert.Core.Tests;

[TestClass]
public class AppSettingsTests
{
    [TestMethod]
    public void AutomaticInstallationRequiresOptIn()
    {
        using var directory = new TemporaryDirectory();
        var path = directory["Settings.json"];
        var settings = new AppSettings(path);
        Assert.IsFalse(settings.InstallUpdatesOnQuit);
        settings.InstallUpdatesOnQuit = true;
        Assert.IsTrue(new AppSettings(path).InstallUpdatesOnQuit);
        settings.InstallUpdatesOnQuit = false;
        Assert.IsFalse(new AppSettings(path).InstallUpdatesOnQuit);
    }

    [TestMethod]
    public void ChangesAreSavedAtOnce()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "new folder", "Settings.json");
        var settings = new AppSettings(file);
        Assert.AreEqual((ExamAppearance.Computer, ExamTextSize.Regular, 14.0, true, null), (settings.ExamAppearance, settings.ExamTextSize, settings.TextSize, settings.ChecksForUpdates, settings.Language));
        var log = new ChangeLog(settings);
        settings.ExamAppearance = ExamAppearance.Native;
        settings.ExamAppearance = ExamAppearance.Native;
        settings.TextSize = 99;
        settings.CustomPack = @"C:\Users\me\题库.ieltspack";
        settings.ChecksForUpdates = false;
        Assert.AreEqual("ExamAppearance TextSize CustomPack ChecksForUpdates", log.Take());

        var reloaded = new AppSettings(file);
        Assert.AreEqual((ExamAppearance.Native, 22.0, @"C:\Users\me\题库.ieltspack", false), (reloaded.ExamAppearance, reloaded.TextSize, reloaded.CustomPack, reloaded.ChecksForUpdates));
        reloaded.CustomPack = null;
        Assert.IsNull(new AppSettings(file).CustomPack);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("[1, 2]")]
    [DataRow("{\"ExamAppearance\": ")]
    [DataRow("{\"ExamAppearance\": \"Paper\", \"TextSize\": \"big\", \"ChecksForUpdates\": 3, \"ExamTextSize\": \"77\", \"Language\": {}}")]
    public void DamagedFileGivesTheStandardSettings(string content)
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory["Settings.json"], content);
        var settings = new AppSettings(directory["Settings.json"]);
        Assert.AreEqual((ExamAppearance.Computer, ExamTextSize.Regular, 14.0, true, null), (settings.ExamAppearance, settings.ExamTextSize, settings.TextSize, settings.ChecksForUpdates, settings.Language));
        settings.TextSize = 15;
        Assert.AreEqual(15, new AppSettings(directory["Settings.json"]).TextSize);
    }

    [TestMethod]
    public void SettingsHeldByAnotherProgramAreNotReplaced()
    {
        if (!HeldFile.IsPossible) Assert.Inconclusive("needs a user without special rights");
        using var directory = new TemporaryDirectory();
        new AppSettings(directory["Settings.json"]).TextSize = 20;
        AppSettings settings;
        using (new HeldFile(directory["Settings.json"])) settings = new AppSettings(directory["Settings.json"]);
        settings.WindowPlacement = "1,2,3,4";
        Assert.AreEqual((20, null), (new AppSettings(directory["Settings.json"]).TextSize, new AppSettings(directory["Settings.json"]).WindowPlacement));
    }

    [TestMethod]
    public void SettingsOfANewerVersionAreKept()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory["Settings.json"], """{"Future": [1, 2]}""");
        new AppSettings(directory["Settings.json"]).TextSize = 15;
        Assert.Contains("Future", File.ReadAllText(directory["Settings.json"]));
    }

    [TestMethod]
    public void BundledPackMakesTheOfflineEdition()
    {
        using var directory = new TemporaryDirectory();
        Assert.IsNull(new AppPaths(new LaunchOptions([], true), directory.Path).BundledPack);
        // The installer keeps the name of the download, which contains the version.
        File.WriteAllText(directory["IELTS-Expert-2026.12.22.ieltspack"], "");
        Assert.AreEqual(directory["IELTS-Expert-2026.12.22.ieltspack"], new AppPaths(new LaunchOptions([], true), directory.Path).BundledPack);
        var paths = new AppPaths(new LaunchOptions(["-SupportDirectory", directory.Path, "-PackBaseURL", "http://127.0.0.1:8000/"], true), directory.Path);
        Assert.AreEqual(directory["Settings.json"], paths.Settings);
        Assert.AreEqual("http://127.0.0.1:8000/", paths.Configuration.PackFolder());
    }

    [TestMethod]
    public void TextSizeStopsAtBothEnds()
    {
        Assert.AreEqual(ExamTextSize.Regular, ExamTextSize.Regular.Stepped(-1));
        Assert.AreEqual(ExamTextSize.Large, ExamTextSize.Regular.Stepped(1));
        Assert.AreEqual(ExamTextSize.ExtraLarge, ExamTextSize.ExtraLarge.Stepped(1));
    }

    /// <summary>The library changes settings on its own threads, but only the thread of the interface may hear about it.</summary>
    [OneThreadTest]
    public async Task ChangesOfTheLibraryAreReportedOnTheThreadOfTheInterface()
    {
        using var directory = new TemporaryDirectory();
        var settings = new AppSettings(directory["Settings.json"]);
        var library = settings.ForLibrary(InterfaceThread.Current);
        var thread = Environment.CurrentManagedThreadId;
        List<(string?, int)> changes = [];
        settings.PropertyChanged += (_, args) => changes.Add((args.PropertyName, Environment.CurrentManagedThreadId));
        await Task.Run(() =>
        {
            library.SetUsesOnlinePack(true);
            library.SetUsesOnlinePack(true);
            library.SetCustomPack("a.ieltspack");
            library.SetSkippedVersion("2.0.0");
            Assert.AreEqual(("a.ieltspack", true, "2.0.0", true), (library.CustomPack(), library.UsesOnlinePack(), library.SkippedVersion(), library.ChecksForUpdates()));
        });
        await Task.Yield();
        Assert.AreSequenceEqual([(nameof(AppSettings.UsesOnlinePack), thread), (nameof(AppSettings.CustomPack), thread), (nameof(AppSettings.SkippedVersion), thread)], changes);
        Assert.AreEqual("a.ieltspack", new AppSettings(directory["Settings.json"]).CustomPack);
    }

    [TestMethod]
    public void ManyThreadsCanUseTheSettings()
    {
        using var directory = new TemporaryDirectory();
        var settings = new AppSettings(directory["Settings.json"]);
        Parallel.For(0, 200, index =>
        {
            if (index % 2 == 0) settings.CustomPack = $"{index}.ieltspack";
            else settings.TextSize = 11 + index % 5;
            Assert.IsGreaterThanOrEqualTo(11, settings.TextSize);
        });
        Assert.AreEqual((settings.CustomPack, settings.TextSize), (new AppSettings(directory["Settings.json"]).CustomPack, new AppSettings(directory["Settings.json"]).TextSize));
    }
}
