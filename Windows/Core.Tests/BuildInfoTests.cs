namespace IELTSExpert.Core.Tests;

[TestClass]
public class BuildInfoTests
{
    /// <summary>The build reads them from the settings file of the Mac app, whose syntax is easy to misread.</summary>
    [TestMethod]
    public void ValuesComeFromTheSharedSettings()
    {
        var file = Path.Combine(TestPaths.Repository, "App", "Config.xcconfig");
        var values = File.ReadAllLines(file).Where(line => !line.StartsWith("//", StringComparison.Ordinal) && line.Contains('=', StringComparison.Ordinal))
            .Select(line => line.Split('=', 2)).ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim().Replace("$()", "", StringComparison.Ordinal));
        Assert.AreEqual(values["MARKETING_VERSION"], BuildInfo.Version);
        Assert.AreEqual(values["PACK_BASE_URL"], BuildInfo.PackBaseURL);
        Assert.AreEqual(values["GITHUB_REPOSITORY"], BuildInfo.Repository);
        Assert.IsTrue(Uri.TryCreate(BuildInfo.PackBaseURL, UriKind.Absolute, out var address) && address.Scheme == "https");
    }
}
