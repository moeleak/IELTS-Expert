using IELTSExpert.Core.Settings;

namespace IELTSExpert.Core.Tests.Settings;

[TestClass]
public class LaunchOptionsTests
{
    [TestMethod]
    public void OptionsAndFilesAreKeptApart()
    {
        var options = new LaunchOptions(["-Language", "zh-Hans", @"C:\Packs\my pack.ieltspack", "-Dark", "1"], acceptsOptions: true);
        Assert.AreEqual("zh-Hans", options["language"]);
        Assert.IsTrue(options.IsOn("Dark"));
        Assert.IsFalse(options.IsOn("FakeAudio"));
        Assert.AreEqual(@"C:\Packs\my pack.ieltspack", options.File);
    }

    [TestMethod]
    public void ReleaseBuildsOnlyOpenFiles()
    {
        var options = new LaunchOptions(["-PackBaseURL", "http://localhost", "a.ieltspack"], acceptsOptions: false);
        Assert.IsNull(options["PackBaseURL"]);
        Assert.AreEqual("a.ieltspack", options.File);
    }

    [TestMethod]
    public void RestartKeepsTheOptionsAndWaitsForTheOldProcess()
    {
        var first = new LaunchOptions(["-SupportDirectory", "x y", "a.ieltspack"], acceptsOptions: true);
        Assert.IsNull(first.Predecessor);
        var second = new LaunchOptions(first.Relaunch(12), acceptsOptions: true);
        Assert.AreEqual((12, "x y", null), (second.Predecessor, second["SupportDirectory"], second.File));
        Assert.AreEqual("-SupportDirectory x y -After 13", string.Join(' ', second.Relaunch(13)));
        // Released versions need this one option too.
        Assert.AreEqual(13, new LaunchOptions(second.Relaunch(13), acceptsOptions: false).Predecessor);
    }

    [TestMethod]
    public void OptionsReplaceSettings()
    {
        var settings = new AppSettings();
        settings.Apply(new LaunchOptions(["-PackPath", "a.ieltspack", "-ExamAppearance", "native", "-UpdateChecks", "NO"], acceptsOptions: true));
        Assert.AreEqual(("a.ieltspack", ExamAppearance.Native, false), (settings.CustomPack, settings.ExamAppearance, settings.ChecksForUpdates));
        settings.Apply(new LaunchOptions([], acceptsOptions: true));
        Assert.AreEqual(("a.ieltspack", ExamAppearance.Native, false), (settings.CustomPack, settings.ExamAppearance, settings.ChecksForUpdates));
    }
}
