using System.Collections.Concurrent;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Tests.Format;

namespace IELTSExpert.Core.Tests.Settings;

[TestClass]
public class SingleInstanceTests
{
    [TestMethod]
    public async Task ManyCopiesInARowAllGetThrough()
    {
        using var directory = new TemporaryDirectory();
        using var calls = new BlockingCollection<string?>();
        Task listening;
        using (var first = SingleInstance.Claim(directory.Path))
        {
            Assert.IsNotNull(first);
            listening = first.ListenAsync(calls.Add);
            var files = Enumerable.Range(0, 300).Select(index => directory[$"{index}.ieltspack"]).ToList();
            // Not waiting for the answers makes the calls arrive while the first copy is still busy with the last one.
            foreach (var file in files) Assert.IsTrue(SingleInstance.HandOver(directory.Path, file), file);
            foreach (var file in files)
            {
                Assert.IsTrue(calls.TryTake(out var received, TimeSpan.FromSeconds(10)), file);
                Assert.AreEqual(file, received);
            }
        }
        await listening;
    }

    [TestMethod]
    public async Task SecondCopyPassesItsFileToTheFirst()
    {
        using var directory = new TemporaryDirectory();
        using var other = new TemporaryDirectory();
        using var calls = new BlockingCollection<string?>();
        Task listening;
        using (var first = SingleInstance.Claim(directory.Path))
        {
            Assert.IsNotNull(first);
            listening = first.ListenAsync(calls.Add);
            Assert.IsNull(SingleInstance.Claim(directory.Path + Path.DirectorySeparatorChar));
            using (var another = SingleInstance.Claim(other.Path)) Assert.IsNotNull(another);

            foreach (var file in new[] { null, directory["my 题库.ieltspack"], null })
            {
                Assert.IsTrue(SingleInstance.HandOver(directory.Path, file));
                Assert.IsTrue(calls.TryTake(out var received, TimeSpan.FromSeconds(10)));
                Assert.AreEqual(file, received);
            }
        }
        await listening;
        // The folder is free again.
        using var next = SingleInstance.Claim(directory.Path);
        Assert.IsNotNull(next);
    }
}
