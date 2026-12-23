using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Library;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Source;
using IELTSExpert.Core.Tests.Format;
using IELTSExpert.Core.Tests.Source;

namespace IELTSExpert.Core.Tests.Library;

/// <summary>Which question pack each edition opens, and what the user can change.</summary>
[TestClass]
public sealed class LibraryModelTests : IDisposable
{
    private sealed class Offline : IHttpFetcher
    {
        public Task<byte[]> FetchAsync(Uri address, long offset, int count, long? total, Action<int>? progress, CancellationToken cancellation) => throw PackException.Network("offline");
        public Task<byte[]> FetchAsync(Uri address, int limit, CancellationToken cancellation) => throw PackException.Network("offline");
    }

    /// <summary>A slow connection: requests wait until the test lets them through.</summary>
    private sealed class SlowFetcher(IHttpFetcher fetcher) : IHttpFetcher
    {
        private TaskCompletionSource? gate;
        private bool canCancel;

        /// <param name="canCancel">Whether a request ends as soon as it is cancelled. Otherwise its answer still arrives later.</param>
        public void Hold(bool canCancel = false) => (gate, this.canCancel) = (new TaskCompletionSource(), canCancel);

        public void Release() => gate?.TrySetResult();

        public void Break() => gate?.TrySetException(PackException.Network("timed out"));

        public async Task<byte[]> FetchAsync(Uri address, long offset, int count, long? total, Action<int>? progress, CancellationToken cancellation)
        {
            if (gate is not null) await gate.Task.WaitAsync(canCancel ? cancellation : CancellationToken.None).ConfigureAwait(false);
            return await fetcher.FetchAsync(address, offset, count, total, progress, cancellation).ConfigureAwait(false);
        }

        public async Task<byte[]> FetchAsync(Uri address, int limit, CancellationToken cancellation)
        {
            if (gate is not null) await gate.Task.WaitAsync(canCancel ? cancellation : CancellationToken.None).ConfigureAwait(false);
            return await fetcher.FetchAsync(address, limit, cancellation).ConfigureAwait(false);
        }
    }

    private readonly TemporaryDirectory directory = new();
    private readonly HttpFetcher fetcher = new();

    public void Dispose()
    {
        fetcher.Dispose();
        directory.Dispose();
    }

    private AppSettings Settings => new(directory["Settings.json"]);
    private PackLibrary Online => new(new Uri("https://bucket.example.com/"), directory["Packs"], "1.0.0", new Offline());

    private string Pack(string name, string version = "1")
    {
        PracticeFixture.WritePack(directory[name], name, version);
        return directory[name];
    }

    [OneThreadTest]
    public async Task OfflineEditionAlwaysUsesItsOwnPack()
    {
        string bundled = Pack("bundled.ieltspack"), other = Pack("other.ieltspack");
        // Chosen earlier in the standard edition, which shares the settings.
        using (var standard = new LibraryModel(null, null, Settings)) await standard.OpenCustomPackAsync(other);

        using var library = new LibraryModel(bundled, Online, Settings);
        Assert.IsTrue(!library.CanChoosePack && library.Online is null && library.CustomPack is null);
        await library.OpenAsync();
        Assert.AreEqual("bundled.ieltspack", library.Content?.PackID);
        Assert.IsNotNull(await library.OpenCustomPackAsync(other));
        Assert.AreEqual("bundled.ieltspack", library.Content?.PackID);
        await library.OpenOnlinePackAsync();
        Assert.AreEqual("bundled.ieltspack", library.Content?.PackID);
    }

    [OneThreadTest]
    public async Task StandardEditionAsksFirstAndRemembersTheFile()
    {
        var file = Pack("mine.ieltspack");
        using (var library = new LibraryModel(null, Online, Settings))
        {
            await library.OpenAsync();
            Assert.IsInstanceOfType<LibraryPhase.Choosing>(library.Phase);
            Assert.IsNull(await library.OpenCustomPackAsync(file));
            Assert.AreEqual("mine.ieltspack", library.Content?.PackID);
            Assert.IsNull(library.OnlinePackVersion);
            Assert.IsFalse(library.IsStreaming);
        }
        using var relaunched = new LibraryModel(null, Online, Settings);
        await relaunched.OpenAsync();
        Assert.AreEqual("mine.ieltspack", relaunched.Content?.PackID);
    }

    [OneThreadTest]
    public async Task MissingFileIsReportedInsteadOfUsingAnotherPack()
    {
        var file = Pack("mine.ieltspack");
        using var library = new LibraryModel(null, Online, Settings);
        await library.OpenCustomPackAsync(file);
        // The app doesn't prevent the user from moving the file, even while it is open.
        File.Move(file, directory["elsewhere"]);
        await library.OpenAsync();
        Assert.IsInstanceOfType<LibraryPhase.Failed>(library.Phase);
        Assert.Contains("mine.ieltspack", ((LibraryPhase.Failed)library.Phase).Message);
    }

    [OneThreadTest]
    public async Task DamagedFileDoesNotReplaceTheOneInUse()
    {
        var file = Pack("mine.ieltspack");
        await File.WriteAllTextAsync(directory["text.ieltspack"], "This is not a question pack, but it is long enough to have a header if it were one. It has more than 64 bytes.");
        using var library = new LibraryModel(null, Online, Settings);
        await library.OpenCustomPackAsync(file);
        Assert.Contains("text.ieltspack", await library.OpenCustomPackAsync(directory["text.ieltspack"]) ?? "");
        Assert.AreEqual(("mine.ieltspack", file), (library.Content?.PackID, Settings.CustomPack));
        Assert.HasCount(2, (await library.Content!.Reader.ExamAsync("r1")).Questions.ToList());
    }

    [OneThreadTest]
    public async Task ChoosingTheOnlinePackIsRememberedAndCanBeChanged()
    {
        var file = Pack("mine.ieltspack");
        using var library = new LibraryModel(null, Online, Settings);
        await library.OpenCustomPackAsync(file);
        await library.OpenOnlinePackAsync();
        // There is no network, but the choice stays, so that trying again uses the online pack.
        Assert.IsInstanceOfType<LibraryPhase.Failed>(library.Phase);
        Assert.IsTrue(library.UsesOnlinePack && library.CustomPack is null);
        using (var relaunched = new LibraryModel(null, Online, Settings)) Assert.IsTrue(relaunched.UsesOnlinePack);

        await library.OpenCustomPackAsync(file);
        Assert.IsFalse(library.UsesOnlinePack);
        Assert.AreEqual("mine.ieltspack", library.Content?.PackID);
        using (var relaunched = new LibraryModel(null, Online, Settings)) Assert.IsFalse(relaunched.UsesOnlinePack);
    }

    [OneThreadTest]
    public async Task WithoutBucketOnlyFilesCanBeOpened()
    {
        using var library = new LibraryModel(null, null, Settings);
        await library.OpenOnlinePackAsync();
        await library.OpenAsync();
        Assert.IsInstanceOfType<LibraryPhase.Choosing>(library.Phase);
    }

    // MARK: Online

    private (RangeServer Server, LibraryModel Library) Serve(Func<string, long?>? freeSpace = null, IHttpFetcher? connection = null)
    {
        Directory.CreateDirectory(directory["bucket"]);
        Publish("1");
        var server = new RangeServer(directory["bucket"]);
        return (server, new LibraryModel(null, new PackLibrary(server.Base, directory["Packs"], "1.0.0", connection ?? fetcher), Settings, freeSpace));
    }

    private void Publish(string version)
    {
        var file = Path.Combine(directory["bucket"], $"pack-{version}.ieltspack");
        PracticeFixture.WritePack(file, "online", version);
        File.WriteAllText(
            Path.Combine(directory["bucket"], "latest.json"),
            $$"""{"packID":"online","version":"{{version}}","file":"pack-{{version}}.ieltspack","size":{{new FileInfo(file).Length}},"minimumAppVersion":"1.0.0"}""");
    }

    [OneThreadTest]
    public async Task OnlinePackDownloadsWhatIsNeededAndThenEverything()
    {
        var (server, library) = Serve();
        using var _ = server;
        using var __ = library;
        await library.OpenOnlinePackAsync();
        Assert.AreEqual(("online", "1", true), (library.Content?.PackID, library.OnlinePackVersion, library.IsStreaming));
        Assert.IsEmpty(library.DownloadedUnits);
        var missing = library.MissingBytes;

        await library.PrepareAsync(library.Content!.Paths("l1"));
        Assert.IsTrue(library.DownloadedUnits.SetEquals(["l1"]));
        Assert.IsTrue(library.MissingBytes > 0 && library.MissingBytes < missing);

        // What is on this computer is known as soon as the pack is shown, because the list is created at once.
        var counts = new List<(int, bool)>();
        void Count(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(LibraryModel.Phase) && library.Content is not null) counts.Add((library.DownloadedUnits.Count, library.IsStreaming));
        }
        library.PropertyChanged += Count;
        await library.OpenAsync();
        await library.ClearDownloadsAsync();
        library.PropertyChanged -= Count;
        Assert.AreSequenceEqual([(1, true), (0, true)], counts);

        var thread = Environment.CurrentManagedThreadId;
        library.PropertyChanged += (_, _) => Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
        library.StartFullDownload();
        Assert.IsInstanceOfType<FullDownload.Running>(library.FullDownload);
        await WaitAsync(() => library.FullDownload is not FullDownload.Running);
        Assert.IsInstanceOfType<FullDownload.Idle>(library.FullDownload);
        Assert.AreEqual((0L, false, 4), (library.MissingBytes, library.IsStreaming, library.DownloadedUnits.Count));

        // Everything is on this computer now, so the pack opens without a network.
        library.Dispose();
        using var offline = new LibraryModel(null, Online, Settings);
        await offline.OpenAsync();
        Assert.AreEqual("online", offline.Content?.PackID);
    }

    [OneThreadTest]
    public async Task NewVersionReplacesTheOldOneWhileItIsOpen()
    {
        var (server, library) = Serve();
        using var _ = server;
        using var __ = library;
        await library.OpenOnlinePackAsync();
        Publish("2");
        Assert.IsTrue(await library.InstallAsync(await library.Online!.LatestReleaseAsync()));
        Assert.AreEqual("2", library.OnlinePackVersion);
        Assert.IsFalse(Directory.EnumerateFiles(directory["Packs"]).Any(file => Path.GetFileName(file).Contains("pack-1", StringComparison.Ordinal)));

        await library.ClearDownloadsAsync();
        Assert.AreEqual("2", library.OnlinePackVersion);
        Assert.IsEmpty(library.DownloadedUnits);
    }

    [OneThreadTest]
    public async Task ExerciseGoesOnWhileTheOldVersionIsReplaced()
    {
        var (server, library) = Serve();
        using var _ = server;
        using var __ = library;
        await library.OpenOnlinePackAsync();
        var old = library.Content!;
        var exercise = old.Lease();
        Publish("2");
        await library.InstallAsync(await library.Online!.LatestReleaseAsync());
        Assert.AreEqual("2", library.OnlinePackVersion);
        Assert.HasCount(2, (await old.Reader.ExamAsync("r1")).Questions.ToList());
        exercise.Dispose();
        exercise.Dispose();
        await Assert.ThrowsAsync<OperationCanceledException>(() => old.Reader.CatalogAsync());
        Assert.HasCount(2, (await library.Content!.Reader.ExamAsync("r1")).Questions.ToList());
    }

    [OneThreadTest]
    [DataRow(true)]
    [DataRow(false)]
    public async Task FileOpenedDuringASlowConnectionStays(bool isWorking)
    {
        var connection = new SlowFetcher(fetcher);
        var (server, library) = Serve(connection: connection);
        using var _ = server;
        using var __ = library;
        connection.Hold();
        var connecting = library.OpenOnlinePackAsync();
        Assert.IsNull(await library.OpenCustomPackAsync(Pack("mine.ieltspack")));
        Assert.AreEqual("mine.ieltspack", library.Content?.PackID);
        if (isWorking) connection.Release();
        else connection.Break();
        await connecting;
        Assert.AreEqual(("mine.ieltspack", false), (library.Content?.PackID, library.UsesOnlinePack));
        Assert.HasCount(2, (await library.Content!.Reader.ExamAsync("r1")).Questions.ToList());
    }

    [OneThreadTest]
    public async Task ChoosingAFileCancelsAnUpdate()
    {
        var connection = new SlowFetcher(fetcher);
        var (server, library) = Serve(connection: connection);
        using var _ = server;
        using var __ = library;
        await library.OpenOnlinePackAsync();
        Publish("2");
        var release = await library.Online!.LatestReleaseAsync();
        connection.Hold();
        var installing = library.InstallAsync(release);
        Assert.IsTrue(library.IsInstalling);
        await library.OpenCustomPackAsync(Pack("mine.ieltspack"));
        connection.Release();
        Assert.IsFalse(await installing);
        Assert.AreEqual(("mine.ieltspack", false), (library.Content?.PackID, library.IsInstalling));
        await library.OpenOnlinePackAsync();
        Assert.AreEqual("1", library.OnlinePackVersion);
    }

    [OneThreadTest]
    public async Task FullDownloadGoesOnWithTheNewVersion()
    {
        var connection = new SlowFetcher(fetcher);
        var (server, library) = Serve(connection: connection);
        using var _ = server;
        using var __ = library;
        await library.OpenOnlinePackAsync();
        Publish("2");
        var release = await library.Online!.LatestReleaseAsync();
        connection.Hold(canCancel: true);
        library.StartFullDownload();
        // The first requests are on their way.
        await Task.Delay(50);
        var installing = library.InstallAsync(release);
        await WaitAsync(() => library.FullDownload is not FullDownload.Running);
        // The rest of the old version isn't needed any more.
        library.StartFullDownload();
        Assert.IsNotInstanceOfType<FullDownload.Running>(library.FullDownload);
        Assert.AreEqual(("1", true), (library.OnlinePackVersion, library.IsInstalling));
        connection.Release();
        await installing;
        Assert.IsInstanceOfType<FullDownload.Running>(library.FullDownload);
        await WaitAsync(() => library.FullDownload is not FullDownload.Running);
        Assert.IsInstanceOfType<FullDownload.Idle>(library.FullDownload);
        Assert.AreEqual(("2", 0L), (library.OnlinePackVersion, library.MissingBytes));
    }

    [OneThreadTest]
    public async Task ChangesOfTheSourceAreReported()
    {
        var (server, library) = Serve();
        using var _ = server;
        using var __ = library;
        await library.OpenOnlinePackAsync();
        (string?, bool, string?) seen = default;
        library.PropertyChanged += (_, _) => seen = (library.CustomPack, library.UsesOnlinePack, library.OnlinePackVersion);
        var file = Pack("mine.ieltspack");
        await library.OpenCustomPackAsync(file);
        Assert.AreEqual((file, false, null), seen);
        await library.OpenOnlinePackAsync();
        Assert.AreEqual((null, true, "1"), seen);
    }

    /// <summary>A file named on the command line is relative to the folder of the console.</summary>
    [OneThreadTest]
    public async Task ChosenFileIsFoundFromAnotherFolder()
    {
        var file = Pack("mine.ieltspack");
        using var library = new LibraryModel(null, Online, Settings);
        await library.OpenCustomPackAsync(Path.GetRelativePath(Environment.CurrentDirectory, file));
        Assert.AreEqual(file, Settings.CustomPack);
    }

    [OneThreadTest]
    public async Task FullDownloadNeedsEnoughSpace()
    {
        var (server, library) = Serve(_ => 100L << 20);
        using var _ = server;
        using var __ = library;
        await library.OpenOnlinePackAsync();
        library.StartFullDownload();
        Assert.IsTrue(library.FullDownload is FullDownload.Paused { Message: not null });
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++) await Task.Delay(20);
    }
}
