using System.Collections.Concurrent;

namespace IELTSExpert.Core.Tests;

/// <summary>What the library decides is tested in Rust. These tests are about what reaches the views.</summary>
[TestClass]
public sealed class LibraryModelTests : IDisposable
{
    private readonly TemporaryDirectory directory = new();
    private readonly HttpFetcher fetcher = LibraryModel.CreateFetcher();
    private RangeServer? server;

    public void Dispose()
    {
        server?.Dispose();
        fetcher.Dispose();
        directory.Dispose();
    }

    private string Bucket => directory["bucket"];

    private void Publish(string version)
    {
        Directory.CreateDirectory(Bucket);
        var file = Path.Combine(Bucket, $"pack-{version}.ieltspack");
        File.Copy(Sample.File, file);
        File.WriteAllText(
            Path.Combine(Bucket, "latest.json"),
            $$"""{"packID":"ielts-expert.sample","version":"{{version}}","file":"pack-{{version}}.ieltspack","size":{{new FileInfo(file).Length}},"minimumAppVersion":"1.0.0"}""");
    }

    private AppConfiguration Configuration(string? address = null, string? bundled = null) => new("1.0.0", directory.Path, bundled, TestPackAddress: address, Repository: "owner/repo", TestReleaseAddress: $"{address}release.json");

    private AppConfiguration Serve()
    {
        Publish("1");
        server = new RangeServer(Bucket);
        return Configuration(server.Base.AbsoluteUri);
    }

    /// <summary>Windows needs two seconds to find out that a server isn't there, and the library tries several times.</summary>
    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 6000 && !condition(); attempt++) await Task.Delay(20);
        Assert.IsTrue(condition());
    }

    [OneThreadTest]
    public async Task ChoiceOfTheUserIsKeptInTheSettings()
    {
        var settings = new AppSettings(directory["Settings.json"]);
        var changes = new ChangeLog(settings);
        using (var library = new LibraryModel(Configuration(), settings, fetcher))
        {
            var log = new ChangeLog(library);
            await library.OpenAsync();
            Assert.IsInstanceOfType<LibraryPhase.Choosing>(library.Phase);
            Assert.AreEqual((null, true, false, "Phase"), (library.Content, library.CanChoosePack, library.HasOnlinePack, log.Take()));
            Assert.IsNull(await library.OpenCustomPackAsync(Sample.File));
            Assert.AreEqual(("ielts-expert.sample", Sample.File), (library.Content?.PackId(), library.CustomPack));
            Assert.AreSequenceEqual(["Content", "CustomPack", "Phase"], log.Take().Split(' ').Distinct().Order());
            await Task.Yield();
            Assert.AreEqual("CustomPack UsesOnlinePack", changes.Take());
            Assert.Contains("Settings.json", await library.OpenCustomPackAsync(directory["Settings.json"]) ?? "");
            var content = library.Content;
            Assert.AreSame(content, library.Content);
            Assert.AreEqual("sample-r1", (await content!.Exam("sample-r1")).Id);
        }
        using var relaunched = new LibraryModel(Configuration(), new AppSettings(directory["Settings.json"]), fetcher);
        await relaunched.OpenAsync();
        Assert.IsInstanceOfType<LibraryPhase.Ready>(relaunched.Phase);
    }

    [OneThreadTest]
    public async Task OfflineEditionUsesItsOwnPack()
    {
        using var library = new LibraryModel(Configuration(bundled: Sample.File), new AppSettings(), fetcher);
        Assert.IsFalse(library.CanChoosePack);
        await library.OpenAsync();
        Assert.IsNotNull(library.Content);
    }

    [OneThreadTest]
    public async Task ListShowsTheRecords()
    {
        using var sample = await Sample.OpenAsync();
        using (var run = await sample.Context.ExerciseAsync("sample-r2"))
        {
            run.Start();
            run.Session.Place("ii", 14);
            run.Submit();
        }
        using var list = sample.Library.List(SidebarSection.Reading, sample.Context);
        Assert.HasCount(3, list.Rows);
        Assert.HasCount(3, list.Choices.Parts);
        var order = new LibraryOrder(LibraryColumn.Title, IsDescending: true);
        Assert.AreSequenceEqual(["sample-r3", "sample-r2", "sample-r1"], list.Arranged(new LibraryFilter(), order).Select(row => row.Id));
        var row = list.Arranged(new LibraryFilter(Status: RowStatus.Done), order).Single();
        Assert.AreEqual("sample-r2", row.Id);
        Assert.AreSame(list.Rows.Single(other => other.Id == "sample-r2"), row);
        using var words = sample.Library.List(SidebarSection.Spelling, sample.Context);
        Assert.AreEqual((1, false), (words.Rows.Count, words.HasMisspelledWords));
        // A list is a copy, so a new one has the same rows, which RowUpdate can compare.
        using var again = sample.Library.List(SidebarSection.Reading, sample.Context);
        Assert.AreSequenceEqual(list.Rows, again.Rows);
    }

    private sealed class Reports : IProgress<DownloadProgress>
    {
        public ConcurrentQueue<(DownloadProgress Value, int Thread)> Values { get; } = [];
        public void Report(DownloadProgress value) => Values.Enqueue((value, Environment.CurrentManagedThreadId));
    }

    [OneThreadTest]
    public async Task DownloadsReportToTheThreadOfTheInterface()
    {
        using var library = new LibraryModel(Serve(), new AppSettings(), fetcher);
        var thread = Environment.CurrentManagedThreadId;
        library.PropertyChanged += (_, _) => Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
        await library.OpenOnlinePackAsync();
        Assert.AreEqual((true, "1.0", true), (library.IsStreaming, library.OnlinePackVersion, library.UsesOnlinePack));
        var (content, missing, downloads) = (library.Content!, library.MissingBytes, library.DownloadsRevision);

        var progress = new Reports();
        await library.PrepareAsync(content.Paths("sample-l1"), progress);
        await Task.Yield();
        Assert.IsTrue(!progress.Values.IsEmpty && progress.Values.All(report => report.Thread == thread));
        Assert.AreEqual(progress.Values.Last().Value.Total, progress.Values.Last().Value.Received);
        Assert.IsTrue(library.MissingBytes < missing && library.DownloadsRevision > downloads);

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => library.PrepareAsync(content.Paths("sample-l2"), cancellation: cancellation.Token));

        var log = new ChangeLog(library);
        library.StartFullDownload();
        Assert.IsInstanceOfType<FullDownload.Running>(library.FullDownload);
        await WaitAsync(() => library.FullDownload is FullDownload.Idle);
        Assert.AreEqual((false, 0L), (library.IsStreaming, library.MissingBytes));
        var names = log.Take().Split(' ');
        foreach (var name in new[] { "FullDownload", "MissingBytes", "DownloadedBytes", "IsStreaming", "DownloadsRevision" }) Assert.Contains(name, names);
        Assert.IsFalse(names.Contains("Content") || names.Contains("Phase"));

        await library.ClearDownloadsAsync();
        Assert.AreNotSame(content, library.Content);
        Assert.IsTrue(library.IsStreaming);
    }

    [OneThreadTest]
    public async Task FailedDownloadIsExplained()
    {
        using var library = new LibraryModel(Serve(), new AppSettings(), fetcher);
        await library.OpenOnlinePackAsync();
        server!.Dispose();
        server = null;
        await Assert.ThrowsAsync<PackException.Network>(() => library.PrepareAsync(library.Content!.Paths("sample-l3")));
        library.StartFullDownload();
        await WaitAsync(() => library.FullDownload is FullDownload.Paused { Message: not null });
    }

    [OneThreadTest]
    public async Task NewVersionsAreFoundAndInstalled()
    {
        var configuration = Serve();
        var settings = new AppSettings();
        File.WriteAllText(Path.Combine(Bucket, "release.json"), """
            {"tag_name":"v2.0.0","body":"Notes","draft":false,"prerelease":false,"assets":[
              {"name":"IELTS-Expert-2.0.0.dmg","size":10,"browser_download_url":"https://github.com/owner/repo/releases/download/v2.0.0/IELTS-Expert-2.0.0.dmg"},
              {"name":"IELTS-Expert-2.0.0-Setup.exe","size":10,"browser_download_url":"https://github.com/owner/repo/releases/download/v2.0.0/IELTS-Expert-2.0.0-Setup.exe"}]}
            """);
        using var library = new LibraryModel(configuration, settings, fetcher);
        await library.OpenOnlinePackAsync();
        using var updates = new UpdateModel(configuration, settings, fetcher, library);
        var log = new ChangeLog(updates);
        // The answer takes two seconds, so that the check can be seen.
        await server!.FailAsync("slow", 1);
        var checking = updates.CheckAsync();
        await WaitAsync(() => updates.IsChecking);
        Assert.AreEqual("IsChecking", log.Take());
        var check = await checking;
        Assert.IsInstanceOfType<UpdateCheck.Found>(check, $"{check}");
        Assert.AreSequenceEqual(["AppUpdate", "IsChecking"], log.Take().Split(' ').Order());
        Assert.AreEqual(("2.0.0", null, false), (updates.AppUpdate?.Version, updates.PackUpdate, updates.IsChecking));
        updates.Skip(updates.AppUpdate!);
        Assert.AreEqual((null, "AppUpdate"), (updates.AppUpdate, log.Take()));
        await Task.Yield();
        Assert.AreEqual("2.0.0", settings.SkippedVersion);

        Publish("2");
        updates.StartAutomaticChecks();
        await WaitAsync(() => updates.PackUpdate is not null);
        Assert.AreEqual((null, "2"), (updates.AppUpdate, updates.PackUpdate?.Release.Version));
        var installing = library.InstallAsync(updates.PackUpdate!.Release);
        Assert.IsTrue(await installing);
        updates.PackInstalled();
        Assert.AreEqual(("1.0", null, false), (library.OnlinePackVersion, updates.PackUpdate, library.IsInstalling));
        updates.StopAutomaticChecks();
    }

    /// <summary>The window may be gone before a download ends.</summary>
    [OneThreadTest]
    public async Task ClosingStopsEverything()
    {
        var library = new LibraryModel(Serve(), new AppSettings(), fetcher);
        await library.OpenOnlinePackAsync();
        await server!.FailAsync("slow", 3);
        var preparing = library.PrepareAsync(library.Content!.Paths("sample-l1"));
        library.StartFullDownload();
        var log = new ChangeLog(library);
        library.Dispose();
        await Assert.ThrowsAsync<OperationCanceledException>(() => preparing);
        await Task.Delay(100);
        Assert.AreEqual("", log.Take());
        await library.OpenAsync();
        library.StartFullDownload();
        // Nothing holds the files any more, as soon as the last requests have ended.
        await WaitAsync(() =>
        {
            try { Directory.Delete(Configuration().Downloads(), recursive: true); }
            catch (IOException) { }
            return !Directory.Exists(Configuration().Downloads());
        });
    }
}
