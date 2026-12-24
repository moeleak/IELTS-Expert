using System.Net;

namespace IELTSExpert.Core.Tests;

[TestClass]
public class SyncGroupTests
{
    private sealed class Counter : IMirror
    {
        public int Reads { get; private set; }
        public int Announcements { get; private set; }
        public void Read() => Reads++;
        public void Announce()
        {
            Assert.IsTrue(Reads > Announcements);
            Announcements++;
        }
    }

    [OneThreadTest]
    public async Task ManyNoticesLeadToOneComparison()
    {
        var group = new SyncGroup(InterfaceThread.Current);
        var counter = new Counter();
        group.Add(counter);
        var notices = new LibraryNotices(group);
        Parallel.For(0, 1000, _ => notices.Changed());
        Assert.AreEqual(0, counter.Reads, "not on another thread, and not while this one is busy");
        await Task.Yield();
        Assert.AreEqual((1, 1), (counter.Reads, counter.Announcements));
        notices.Changed();
        group.Remove(counter);
        await Task.Yield();
        Assert.AreEqual(1, counter.Reads);
    }

    [OneThreadTest]
    public async Task ProgressSkipsToTheLatestValue()
    {
        List<DownloadProgress> values = [];
        var notices = new ProgressNotices(new Report(values.Add), InterfaceThread.Current);
        await Task.Run(() =>
        {
            for (var part = 1UL; part <= 100; part++) notices.Progress(part, 100);
        });
        await Task.Yield();
        Assert.IsLessThan(100, values.Count);
        Assert.AreEqual(new DownloadProgress(100, 100), values[^1]);
    }

    private sealed class Report(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    {
        void IProgress<DownloadProgress>.Report(DownloadProgress value) => report(value);
    }

    [TestMethod]
    public void ThreadWithoutInterfaceIsRejected() => Assert.ThrowsExactly<InvalidOperationException>(() => InterfaceThread.Current);
}

[TestClass]
[DoNotParallelize]
public class SystemTests
{
    [TestMethod]
    public void ProxiesComeFromTheSystem()
    {
        var before = HttpClient.DefaultProxy;
        try
        {
            HttpClient.DefaultProxy = new WebProxy("http://proxy.example.com:8080") { BypassList = ["bucket"] };
            Assert.AreEqual("http://proxy.example.com:8080/", new SystemProxies().Proxy("https://api.example.com/releases"));
            Assert.IsNull(new SystemProxies().Proxy("https://bucket.example.com/latest.json"));
        }
        finally { HttpClient.DefaultProxy = before; }
    }

    [TestMethod]
    public void FreeSpaceIsKnown()
    {
        using var directory = new TemporaryDirectory();
        Assert.IsGreaterThan(0UL, new SystemDisk().Available(directory.Path)!.Value);
        Assert.IsGreaterThan(0UL, new SystemDisk().Available(directory["not there yet"])!.Value);
    }
}
