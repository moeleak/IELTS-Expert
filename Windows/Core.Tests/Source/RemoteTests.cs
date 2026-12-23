using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Source;
using IELTSExpert.Core.Tests.Format;
using IELTSExpert.Core.Update;

namespace IELTSExpert.Core.Tests.Source;

[TestClass]
public class RemoteTests
{
    private static readonly (string Path, byte[] Data)[] Media = [.. Enumerable.Range(0, 12).Select(number => ($"media/{number:00}.mp3", Sample.Media(number, 1000 + number * 7)))];

    public TestContext TestContext { get; set; } = null!;

    /// <summary>Directories: bucket/ stands in for the bucket, cache/ is the local cache.</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryDirectory directory = new();

        public Fixture()
        {
            Directory.CreateDirectory(Bucket(""));
            Server = new RangeServer(Bucket(""));
        }

        public RangeServer Server { get; }
        public HttpFetcher Fetcher { get; } = new();
        public PackLibrary Library => new(Server.Base, directory["cache"], "1.0.0", Fetcher);
        public IEnumerable<string> CachedFiles => Directory.EnumerateFiles(directory["cache"]).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal);

        public string Bucket(string name) => Path.Combine(directory["bucket"], name);
        public string Cache(string name) => Path.Combine(directory["cache"], name);

        public void Publish(string version, IEnumerable<(string, byte[])>? media = null, string minimumApp = "1.0", byte[]? catalog = null)
        {
            var file = $"pack-{version}.ieltspack";
            var header = Sample.Write(Bucket(file), version, media ?? Media, catalog);
            File.WriteAllBytes(Bucket(PackRelease.FileName), CoreJson.Write(new PackRelease { PackID = Sample.PackID, Version = version, File = file, Size = header.FileLength, MinimumAppVersion = minimumApp }));
        }

        public Task<RemotePackSource> OpenAsync(string version = "1") => RemotePackSource.OpenAsync(new Uri(Server.Base, $"pack-{version}.ieltspack"), directory["cache"], Fetcher, TimeSpan.FromMilliseconds(5));

        public void Dispose()
        {
            Server.Dispose();
            Fetcher.Dispose();
            // On Windows this fails when the code under test left a file open.
            directory.Dispose();
        }
    }

    private static async Task ThrowsAsync(PackException expected, Func<Task> action) => Assert.AreEqual(expected, await Assert.ThrowsExactlyAsync<PackException>(action));

    [TestMethod]
    public async Task OpensWithTwoRequestsAndCachesEntries()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        using (var reader = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken))
        {
            var source = (RemotePackSource)reader.Source;
            await reader.CatalogAsync(TestContext.CancellationToken);
            // Header and tail
            Assert.AreEqual(2, await fixture.Server.RequestsAsync());
            Assert.IsTrue(source.IsAvailable([PackPath.Catalog]));
            Assert.IsFalse(source.IsAvailable(["media/03.mp3"]));
            for (var time = 0; time < 2; time++) CollectionAssert.AreEqual(Media[3].Data, await reader.DataAsync("media/03.mp3", TestContext.CancellationToken));
            Assert.AreEqual(1, await fixture.Server.RequestsAsync());
        }

        // Reopened offline: cached content works, the rest reports a network error.
        await fixture.Server.FailAsync("status-503");
        using var again = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken);
        CollectionAssert.AreEqual(Media[3].Data, await again.DataAsync("media/03.mp3", TestContext.CancellationToken));
        await ThrowsAsync(PackException.Http(503), () => again.DataAsync("media/04.mp3"));
    }

    [TestMethod]
    public async Task PrepareReportsProgressAndMergesNeighbours()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        using var source = await fixture.OpenAsync();
        await fixture.Server.RequestsAsync();
        var seen = new List<DownloadProgress>();
        await source.PrepareAsync(["media/02.mp3", "media/01.mp3", "media/09.mp3"], progress => { lock (seen) seen.Add(progress); }, TestContext.CancellationToken);
        Assert.AreEqual(2, await fixture.Server.RequestsAsync());
        Assert.AreEqual(0, seen[0].Received);
        Assert.AreEqual(seen[^1].Total, seen.Max(progress => progress.Received));
        Assert.IsTrue(source.IsAvailable(["media/01.mp3", "media/02.mp3", "media/09.mp3"]));
        Dictionary<string, IReadOnlyList<string>> groups = new() { ["x"] = ["media/01.mp3", "media/09.mp3"], ["y"] = ["media/01.mp3", "media/03.mp3"], ["z"] = ["missing"] };
        CollectionAssert.AreEquivalent(new[] { "x" }, source.Available(groups).ToArray());
    }

    [TestMethod]
    public async Task FullDownloadEqualsTheOriginal()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        using (var reader = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken))
        {
            var source = (RemotePackSource)reader.Source;
            await reader.DataAsync("media/05.mp3", TestContext.CancellationToken);
            await source.DownloadAllAsync(cancellation: TestContext.CancellationToken);
            Assert.AreEqual(0, source.MissingBytes);
            CollectionAssert.AreEqual(new[] { "pack-1.ieltspack" }, fixture.CachedFiles.ToArray());
            // The file has a new name, and the open reader still works.
            CollectionAssert.AreEqual(Media[5].Data, await reader.DataAsync("media/05.mp3", TestContext.CancellationToken));
        }
        CollectionAssert.AreEqual(await File.ReadAllBytesAsync(fixture.Bucket("pack-1.ieltspack"), TestContext.CancellationToken), await File.ReadAllBytesAsync(fixture.Cache("pack-1.ieltspack"), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ResumesAfterAnInterruption()
    {
        using var fixture = new Fixture();
        // Every entry is larger than half the merge limit, so each needs its own request.
        fixture.Publish("1", Enumerable.Range(0, 4).Select(number => ($"media/{number}.mp3", Sample.Media(number, 5 << 20))));
        using (var source = await fixture.OpenAsync())
        {
            await source.PrepareAsync(["media/0.mp3", "media/2.mp3"], cancellation: TestContext.CancellationToken);
            await fixture.Server.FailAsync("truncate");
            Assert.AreEqual(PackErrorKind.Network, (await Assert.ThrowsExactlyAsync<PackException>(() => source.DownloadAllAsync())).Kind);
        }
        await fixture.Server.FailAsync("none");
        await fixture.Server.RequestsAsync();
        using (var source = await fixture.OpenAsync()) await source.DownloadAllAsync(cancellation: TestContext.CancellationToken);
        // Only fetches 1 and 3; reopening doesn't request the header again. The server may notice only now that a cancelled download had asked for one of them.
        var ranges = (await fixture.Server.RangesAsync()).Distinct().ToList();
        Assert.HasCount(2, ranges);
        foreach (var range in ranges) Assert.IsTrue(range!["bytes=".Length..].Split('-') is [var first, var last] && long.Parse(last, CultureInfo.InvariantCulture) - long.Parse(first, CultureInfo.InvariantCulture) + 1 == 5 << 20, range);
        CollectionAssert.AreEqual(await File.ReadAllBytesAsync(fixture.Bucket("pack-1.ieltspack"), TestContext.CancellationToken), await File.ReadAllBytesAsync(fixture.Cache("pack-1.ieltspack"), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task CancellingKeepsWhatIsDownloaded()
    {
        using var fixture = new Fixture();
        fixture.Publish("1", Enumerable.Range(0, 8).Select(number => ($"media/{number}.mp3", Sample.Media(number, 5 << 20))));
        using var source = await fixture.OpenAsync();
        using var pause = new CancellationTokenSource();
        // Three files are downloaded at a time, so the first one is complete when a fourth one has begun.
        await Assert.ThrowsAsync<OperationCanceledException>(() => source.DownloadAllAsync(progress => { if (progress.Received > 15 << 20) pause.Cancel(); }, pause.Token));
        Assert.IsTrue(source.MissingBytes is > 0 and <= 35 << 20);
        await source.DownloadAllAsync(cancellation: TestContext.CancellationToken);
        Assert.AreEqual(0, source.MissingBytes);
    }

    [TestMethod]
    public async Task BriefFaultsAreRetried()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        using var reader = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken);
        foreach (var (number, mode) in new[] { "status-503", "truncate", "corrupt" }.Index())
        {
            await fixture.Server.FailAsync(mode, 2);
            CollectionAssert.AreEqual(Media[number].Data, await reader.DataAsync(Media[number].Path, TestContext.CancellationToken));
        }
        await fixture.Server.FailAsync("corrupt");
        await ThrowsAsync(PackException.ChecksumMismatch("media/08.mp3"), () => reader.DataAsync("media/08.mp3"));
        Assert.IsFalse(((RemotePackSource)reader.Source).IsAvailable(["media/08.mp3"]));
    }

    [TestMethod]
    public async Task PermanentFaultsFailAtOnce()
    {
        using var fixture = new Fixture();
        fixture.Publish("1", [("media/big.mp3", Sample.Media(1, 30 << 20))]);
        using var reader = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken);
        await fixture.Server.RequestsAsync();
        foreach (var (mode, error) in new[] { ("ignore-range", PackException.RangeNotSupported()), ("wrong-total", PackException.RemoteChanged()), ("status-404", PackException.Http(404)) })
        {
            await fixture.Server.FailAsync(mode);
            await ThrowsAsync(error, () => reader.DataAsync("media/big.mp3"));
            Assert.AreEqual(1, await fixture.Server.RequestsAsync());
        }
    }

    [TestMethod]
    public async Task DamagedCacheIsDownloadedAgain()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        long offset;
        using (var reader = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken))
        {
            offset = reader.Entry("media/02.mp3").Offset;
            await reader.DataAsync("media/02.mp3", TestContext.CancellationToken);
        }
        using (var file = new FileStream(fixture.Cache("pack-1.ieltspack.partial"), FileMode.Open))
        {
            file.Position = offset;
            file.Write(new byte[100]);
        }
        using (var reader = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken)) CollectionAssert.AreEqual(Media[2].Data, await reader.DataAsync("media/02.mp3", TestContext.CancellationToken));

        await File.WriteAllTextAsync(fixture.Cache("pack-1.ieltspack.partial"), "junk", TestContext.CancellationToken);
        using (var reader = await PackReader.OpenAsync(await fixture.OpenAsync(), TestContext.CancellationToken)) CollectionAssert.AreEqual(Media[2].Data, await reader.DataAsync("media/02.mp3", TestContext.CancellationToken));
    }

    /// <summary>A server that accepts the connection and then says nothing must not keep the app waiting forever.</summary>
    [TestMethod]
    public async Task SilentServerIsATimeoutAndPausingIsNot()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var address = new Uri($"http://127.0.0.1:{((System.Net.IPEndPoint)listener.LocalEndpoint).Port}/");
        using var impatient = new HttpFetcher(TimeSpan.FromMilliseconds(200));
        await ThrowsAsync(PackException.Network("the server didn’t answer in time"), () => impatient.FetchAsync(address, 100, CancellationToken.None));
        using var patient = new HttpFetcher();
        using var pause = new CancellationTokenSource(200);
        await Assert.ThrowsAsync<OperationCanceledException>(() => patient.FetchAsync(address, 100, pause.Token));
    }

    /// <summary>A new online pack must not take the size of the whole pack on the disk.</summary>
    [TestMethod]
    public void ReservedFileTakesNoSpace()
    {
        using var directory = new TemporaryDirectory();
        using (var file = new PackFile(directory["a"], FileMode.Create, FileAccess.ReadWrite))
        {
            var watch = Stopwatch.StartNew();
            file.Reserve(3L << 30);
            file.Write([1, 2, 3], (3L << 30) - 3);
            Assert.AreEqual(3L << 30, file.Length);
            // Filling three gigabytes with zeros takes longer than this on any disk.
            Assert.IsLessThan(1000, watch.ElapsedMilliseconds);
        }
        if (OperatingSystem.IsWindows()) Assert.IsTrue(File.GetAttributes(directory["a"]).HasFlag(FileAttributes.SparseFile));
    }

    // MARK: Pack management

    [TestMethod]
    public async Task OpensOnlineOnceAndThenOffline()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        using (var reader = await fixture.Library.OpenAsync(TestContext.CancellationToken)) Assert.AreEqual("1", reader.Manifest.ContentVersion);
        await fixture.Server.FailAsync("status-503");
        using (var reader = await fixture.Library.OpenAsync(TestContext.CancellationToken)) Assert.AreEqual("1", reader.Manifest.ContentVersion);
        Assert.AreEqual("1", fixture.Library.ActiveRelease()?.Version);
    }

    [TestMethod]
    public async Task UpdateReusesUnchangedEntries()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        var library = fixture.Library;
        var old = await library.OpenAsync(TestContext.CancellationToken);
        await ((RemotePackSource)old.Source).PrepareAsync(["media/00.mp3", "media/01.mp3", "media/02.mp3"], cancellation: TestContext.CancellationToken);

        var changed = Media.ToList();
        changed[1] = (changed[1].Path, Sample.Media(99, 1500));
        changed.Insert(1, ("media/00a.mp3", Sample.Media(50, 10)));
        fixture.Publish("2", changed);
        var release = await library.LatestReleaseAsync(TestContext.CancellationToken);
        Assert.IsTrue(release.IsNewer("1"));
        using var updated = await library.InstallAsync(release, TestContext.CancellationToken);
        var source = (RemotePackSource)updated.Source;
        Assert.IsTrue(source.IsAvailable(["media/00.mp3", "media/02.mp3"]));
        Assert.IsFalse(source.IsAvailable(["media/01.mp3"]));
        CollectionAssert.AreEqual(Sample.Media(99, 1500), await updated.DataAsync("media/01.mp3", TestContext.CancellationToken));
        // An old version that is still open stays readable after the switch.
        CollectionAssert.AreEqual(Media[2].Data, await old.DataAsync("media/02.mp3", TestContext.CancellationToken));
        old.Dispose();
        library.RemoveUnused();
        CollectionAssert.AreEqual(new[] { "active.json", "pack-2.ieltspack.have", "pack-2.ieltspack.partial" }, fixture.CachedFiles.ToArray());
    }

    [TestMethod]
    public async Task UpdateOfACompletePackDownloadsNoMedia()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        var library = fixture.Library;
        using (var reader = await library.OpenAsync(TestContext.CancellationToken)) await ((RemotePackSource)reader.Source).DownloadAllAsync(cancellation: TestContext.CancellationToken);
        using (var reader = await library.OpenAsync(TestContext.CancellationToken)) Assert.IsInstanceOfType<FilePackSource>(reader.Source);
        fixture.Publish("2");
        var release = await library.LatestReleaseAsync(TestContext.CancellationToken);
        await fixture.Server.RequestsAsync();
        (await library.InstallAsync(release, TestContext.CancellationToken)).Dispose();
        Assert.AreEqual(2, await fixture.Server.RequestsAsync());
        using (var reader = await library.OpenAsync(TestContext.CancellationToken))
        {
            Assert.IsInstanceOfType<FilePackSource>(reader.Source);
            Assert.AreEqual("2", reader.Manifest.ContentVersion);
        }
    }

    [TestMethod]
    public async Task FailedUpdateKeepsTheOldVersion()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        var library = fixture.Library;
        (await library.OpenAsync(TestContext.CancellationToken)).Dispose();
        fixture.Publish("2");
        File.Delete(fixture.Bucket("pack-2.ieltspack"));
        await ThrowsAsync(PackException.Http(404), async () => await library.InstallAsync(await library.LatestReleaseAsync()));
        using (var reader = await library.OpenAsync(TestContext.CancellationToken)) Assert.AreEqual("1", reader.Manifest.ContentVersion);

        fixture.Publish("3", minimumApp: "1.5");
        await ThrowsAsync(PackException.AppUpdateRequired("1.5"), async () => await library.InstallAsync(await library.LatestReleaseAsync()));
        Assert.AreEqual("1", library.ActiveRelease()?.Version);
    }

    /// <summary>A new version can have content that this app doesn't understand.</summary>
    [TestMethod]
    public async Task VersionWithAnUnreadableCatalogIsNotUsed()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        var library = fixture.Library;
        (await library.OpenAsync(TestContext.CancellationToken)).Dispose();
        fixture.Publish("2", catalog: "{}"u8.ToArray());
        await ThrowsAsync(PackException.Corrupted("can’t parse catalog.json"), async () => await library.InstallAsync(await library.LatestReleaseAsync()));
        Assert.AreEqual("1", library.ActiveRelease()?.Version);
        using var reader = await library.OpenAsync(TestContext.CancellationToken);
        Assert.AreEqual("1", reader.Manifest.ContentVersion);
    }

    [TestMethod]
    [DataRow("active.json")]
    [DataRow("pack-1.ieltspack.partial")]
    [DataRow("pack-1.ieltspack.have")]
    public async Task DownloadsHeldByAnotherProgramAreNotReplaced(string file)
    {
        if (!HeldFile.IsPossible) Assert.Inconclusive("needs a user without special rights");
        using var fixture = new Fixture();
        fixture.Publish("1");
        var library = fixture.Library;
        using (var reader = await library.OpenAsync(TestContext.CancellationToken)) await reader.DataAsync("media/00.mp3", TestContext.CancellationToken);
        fixture.Publish("2");
        using (new HeldFile(Path.Combine(library.Directory, file))) Assert.AreEqual(PackErrorKind.IO, (await Assert.ThrowsExactlyAsync<PackException>(() => library.OpenAsync())).Kind);
        using var again = await library.OpenAsync(TestContext.CancellationToken);
        Assert.AreEqual("1", again.Manifest.ContentVersion);
        Assert.IsTrue(((RemotePackSource)again.Source).IsAvailable(["media/00.mp3"]));
    }

    /// <summary>A cache that can't be read for a moment must not count as a missing one, which would be downloaded again.</summary>
    [TestMethod]
    [DataRow(".partial")]
    [DataRow(".have")]
    public async Task HeldCacheIsNotMissing(string suffix)
    {
        if (!HeldFile.IsPossible) Assert.Inconclusive("needs a user without special rights");
        const string name = "pack-1.ieltspack";
        using var fixture = new Fixture();
        fixture.Publish("1");
        (await fixture.Library.OpenAsync(TestContext.CancellationToken)).Dispose();
        var folder = fixture.Library.Directory;
        using (new HeldFile(Path.Combine(folder, name + suffix))) Assert.AreEqual(PackErrorKind.IO, Assert.ThrowsExactly<PackException>(() => LocalCache.Open(folder, name)).Kind);
        using var cache = LocalCache.Open(folder, name);
        Assert.IsNotNull(cache);
    }

    [TestMethod]
    public async Task BadManifestAndClear()
    {
        using var fixture = new Fixture();
        fixture.Publish("1");
        var library = fixture.Library;
        (await library.OpenAsync(TestContext.CancellationToken)).Dispose();
        library.Clear();
        Assert.IsEmpty(fixture.CachedFiles);
        await File.WriteAllTextAsync(fixture.Bucket(PackRelease.FileName), "<html>", TestContext.CancellationToken);
        await ThrowsAsync(PackException.Corrupted("can’t parse latest.json"), () => library.OpenAsync());
        await File.WriteAllBytesAsync(fixture.Bucket(PackRelease.FileName), new byte[100 << 10], TestContext.CancellationToken);
        await ThrowsAsync(PackException.Corrupted("the server returned too much data"), () => library.LatestReleaseAsync());
    }
}
