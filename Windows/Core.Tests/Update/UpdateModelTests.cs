using System.Text;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Source;
using IELTSExpert.Core.Update;

namespace IELTSExpert.Core.Tests.Update;

[TestClass]
public class UpdateModelTests
{
    private const string Installed = "2026.12.22";
    private static readonly Uri Bucket = new("https://bucket.example.com/ielts/");

    /// <summary>Returns prepared responses by address, without the network.</summary>
    private sealed class StubFetcher(Func<string> github, Func<string> latest) : IHttpFetcher
    {
        public int Count { get; private set; }

        public Task<byte[]> FetchAsync(Uri address, long offset, int count, long? total, Action<int>? progress, CancellationToken cancellation) => throw PackException.RangeNotSupported();

        public Task<byte[]> FetchAsync(Uri address, int limit, CancellationToken cancellation)
        {
            Count++;
            return Task.FromResult(Encoding.UTF8.GetBytes(address.AbsolutePath.EndsWith("/latest.json", StringComparison.Ordinal) ? latest() : github()));
        }
    }

    private static string Release(string tag, bool draft = false, bool prerelease = false, string repository = "owner/repo")
    {
        var version = tag.TrimStart('v');
        return $$"""
            {"tag_name":"{{tag}}","body":"Release notes","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}},"assets":[
              {"name":"IELTS-Expert-{{version}}.dmg","size":10,"browser_download_url":"https://github.com/{{repository}}/releases/download/{{tag}}/IELTS-Expert-{{version}}.dmg"},
              {"name":"IELTS-Expert-{{version}}-Setup.exe","size":10,"browser_download_url":"https://github.com/{{repository}}/releases/download/{{tag}}/IELTS-Expert-{{version}}-Setup.exe"}]}
            """;
    }

    private static string Pack(string version, string minimum = "1.0.0") => $$"""{"packID":"p","version":"{{version}}","file":"P-{{version}}.ieltspack","size":10,"minimumAppVersion":"{{minimum}}"}""";

    private static UpdateModel Model(Func<string> github, Func<string>? latest = null, AppSettings? settings = null, TimeProvider? time = null) =>
        Model(new StubFetcher(github, latest ?? (() => Pack(Installed))), settings, time);

    private static UpdateModel Model(StubFetcher fetcher, AppSettings? settings = null, TimeProvider? time = null) => new(
        new UpdateConfiguration("1.9.0", "owner/repo", AppRelease.Endpoint("owner/repo")), new PackLibrary(Bucket, "unused", "1.9.0", fetcher), fetcher, settings ?? new AppSettings(), time);

    private static Task<string?> CheckAsync(UpdateModel model) => model.CheckManuallyAsync(() => Installed);

    [TestMethod]
    public async Task VersionsAreComparedAsNumbers()
    {
        var model = Model(() => Release("v1.10.0"));
        Assert.IsNull(await CheckAsync(model));
        Assert.AreEqual(new AppUpdate("1.10.0", "Release notes", new Uri("https://github.com/owner/repo/releases/download/v1.10.0/IELTS-Expert-1.10.0-Setup.exe")), model.AppUpdate);
        Assert.IsNull(model.PackUpdate);
        Assert.IsFalse(model.IsChecking);
    }

    [TestMethod]
    [DataRow("v1.9.0", false, false)]
    [DataRow("v1.8.5", false, false)]
    [DataRow("1.9", false, false)]
    [DataRow("v2.0", true, false)]
    [DataRow("v2.0", false, true)]
    public async Task OtherReleasesAreNoUpdate(string tag, bool draft, bool prerelease)
    {
        var model = Model(() => Release(tag, draft, prerelease));
        Assert.IsNull(await CheckAsync(model));
        Assert.IsNull(model.AppUpdate);
    }

    [TestMethod]
    public async Task InstallerFromAnotherRepositoryIsRejected()
    {
        var model = Model(() => Release("v2.0.0", repository: "someone/else"));
        Assert.Contains("2.0.0", (await CheckAsync(model))!);
        Assert.IsNull(model.AppUpdate);
    }

    [TestMethod]
    public async Task FailuresAreExplained()
    {
        Assert.IsNull(await CheckAsync(Model(() => throw PackException.Http(404))), "there is no release yet");
        Assert.AreEqual("GitHub is limiting requests right now. Try again later.", await CheckAsync(Model(() => throw PackException.Http(403))));
        Assert.AreEqual("GitHub returned an unexpected response.", await CheckAsync(Model(() => "<html>")));
        Assert.AreEqual(PackException.Network("offline").Message, await CheckAsync(Model(() => throw PackException.Network("offline"))));
    }

    [TestMethod]
    public async Task PackUpdateSurvivesAFailureOfGitHub()
    {
        var model = Model(() => throw PackException.Network("offline"), () => Pack("2027.1.3"));
        Assert.IsNotNull(await CheckAsync(model));
        Assert.AreEqual(("2027.1.3", false), (model.PackUpdate?.Release.Version, model.PackUpdate?.RequiresAppUpdate));
        model.PackInstalled();
        Assert.IsNull(model.PackUpdate);
    }

    [TestMethod]
    public async Task PackMayRequireANewerApp()
    {
        var model = Model(() => Release("v1.9.0"), () => Pack("2027.1.3", minimum: "1.10"));
        await CheckAsync(model);
        Assert.IsTrue(model.PackUpdate?.RequiresAppUpdate);
    }

    [TestMethod]
    public async Task SkippedVersionStaysHiddenUntilTheUserChecks()
    {
        var time = new ManualTime();
        var model = Model(() => Release("v2.0.0"), time: time);
        await CheckAsync(model);
        model.Skip(model.AppUpdate!);
        Assert.IsNull(model.AppUpdate);
        await AutomaticAsync(model, time, () => Installed);
        Assert.IsNull(model.AppUpdate);
        await CheckAsync(model);
        Assert.AreEqual("2.0.0", model.AppUpdate?.Version);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PackUpdateIsOnlyOfferedForThePackStillInUse(bool changesPack)
    {
        var time = new ManualTime();
        var model = Model(() => Release("v1.9.0"), () => Pack("2027.1.3"), time: time);
        var calls = 0;
        await AutomaticAsync(model, time, () => changesPack && calls++ > 0 ? null : Installed);
        Assert.AreEqual(changesPack ? null : "2027.1.3", model.PackUpdate?.Release.Version);
    }

    [TestMethod]
    public async Task ChecksEveryDayUnlessTurnedOff()
    {
        var time = new ManualTime();
        var settings = new AppSettings { ChecksForUpdates = false };
        var fetcher = new StubFetcher(() => Release("v2.0.0"), () => Pack(Installed));
        var model = Model(fetcher, settings, time);
        using var cancellation = new CancellationTokenSource();
        var checks = model.RunAutomaticChecksAsync(() => Installed, cancellation.Token);
        Assert.AreEqual(0, fetcher.Count);
        settings.ChecksForUpdates = true;
        time.Advance(86_401);
        await WaitAsync(() => model.AppUpdate is not null);
        Assert.AreEqual(2, fetcher.Count);
        time.Advance(80_000);
        Assert.AreEqual(2, fetcher.Count);
        await cancellation.CancelAsync();
        await checks;
    }

    private static async Task AutomaticAsync(UpdateModel model, ManualTime time, Func<string?> installed)
    {
        _ = time;
        using var cancellation = new CancellationTokenSource();
        var checks = model.RunAutomaticChecksAsync(installed, cancellation.Token);
        await WaitAsync(() => !model.IsChecking);
        await cancellation.CancelAsync();
        await checks;
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++) await Task.Delay(10);
    }
}
