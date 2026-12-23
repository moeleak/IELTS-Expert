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
}
