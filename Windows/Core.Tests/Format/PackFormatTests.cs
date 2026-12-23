using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;
using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Tests.Format;

[TestClass]
public class PackFormatTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task WrittenPackIsReadAgain()
    {
        using var directory = new TemporaryDirectory();
        var header = Sample.Write(directory["a.ieltspack"], "7");
        using var reader = await PackReader.OpenAsync(directory["a.ieltspack"], TestContext.CancellationToken);
        Assert.AreEqual(header, reader.Header);
        Assert.AreEqual("7", reader.Manifest.ContentVersion);
        CollectionAssert.AreEqual(Sample.Media(1, 5000), await reader.DataAsync("media/a.mp3", TestContext.CancellationToken));
        CollectionAssert.AreEqual(Sample.Media(2, 33), await reader.DataAsync("media/b.png", TestContext.CancellationToken));
        Assert.IsTrue(reader.Index.Entries.All(entry => entry.Offset % 16 == 0));
        Assert.IsGreaterThanOrEqualTo(header.TailOffset, reader.Index[PackPath.Catalog]!.Offset);
        Assert.AreEqual(PackException.EntryNotFound("nope"), await Assert.ThrowsExactlyAsync<PackException>(() => reader.DataAsync("nope")));
        CollectionAssert.AreEqual(new[] { "a.ieltspack" }, directory.Files.ToArray());
    }

    [TestMethod]
    public void AbandonedWriterLeavesNothingBehind()
    {
        using var directory = new TemporaryDirectory();
        using (var writer = new PackWriter(directory["a.ieltspack"])) writer.Add([1], "x", PackEntryKind.Other);
        Assert.IsEmpty(directory.Files);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/etc/passwd")]
    [DataRow("../x")]
    [DataRow("a/../b")]
    [DataRow("a//b")]
    [DataRow("a/./b")]
    [DataRow("a\\b")]
    [DataRow("a/")]
    public void UnsafePathsAreRejected(string path) => Assert.AreEqual(PackException.InvalidPath(path), Assert.ThrowsExactly<PackException>(() => PackIndex.Validate(path)));

    [TestMethod]
    public void DuplicatePathsAreRejected()
    {
        using var directory = new TemporaryDirectory();
        using var writer = new PackWriter(directory["a.ieltspack"]);
        writer.Add([], "x", PackEntryKind.Other);
        Assert.AreEqual(PackException.DuplicatePath("x"), Assert.ThrowsExactly<PackException>(() => writer.Add([], "x", PackEntryKind.Other)));
    }

    /// <summary>Changes the file, opens it again and returns the error.</summary>
    private async Task<PackException?> ErrorAfterAsync(Func<byte[], byte[]> change)
    {
        using var directory = new TemporaryDirectory();
        Sample.Write(directory["a.ieltspack"]);
        await File.WriteAllBytesAsync(directory["a.ieltspack"], change(await File.ReadAllBytesAsync(directory["a.ieltspack"], TestContext.CancellationToken)), TestContext.CancellationToken);
        try
        {
            using var reader = await PackReader.OpenAsync(directory["a.ieltspack"], TestContext.CancellationToken);
            await reader.DataAsync("media/a.mp3", TestContext.CancellationToken);
            return null;
        }
        catch (PackException error) { return error; }
    }

    [TestMethod]
    public async Task DamageIsDetected()
    {
        static Func<byte[], byte[]> Flip(Func<byte[], int> position, byte bits) => data => { data[position(data)] ^= bits; return data; };
        Assert.IsNull(await ErrorAfterAsync(data => data));
        Assert.AreEqual(PackException.NotAPack(), await ErrorAfterAsync(_ => Encoding.ASCII.GetBytes("hello")));
        Assert.AreEqual(PackException.NotAPack(), await ErrorAfterAsync(_ => new byte[500]));
        Assert.AreEqual(PackException.UnsupportedVersion(2, 0), await ErrorAfterAsync(Flip(_ => 8, 3)));
        Assert.AreEqual(PackException.Corrupted("the header checksum doesn’t match"), await ErrorAfterAsync(Flip(_ => 20, 1)));
        Assert.AreEqual(PackException.ChecksumMismatch("media/a.mp3"), await ErrorAfterAsync(Flip(_ => 100, 1)));
        Assert.AreEqual(PackException.Corrupted("the index checksum doesn’t match"), await ErrorAfterAsync(Flip(data => data.Length - 3, 1)));
        Assert.IsNotNull(await ErrorAfterAsync(data => [.. data, 0]));
    }

    [TestMethod]
    public async Task EveryTruncationIsAnErrorAndNotACrash()
    {
        using var directory = new TemporaryDirectory();
        Sample.Write(directory["a.ieltspack"], media: [("media/a.mp3", Sample.Media(1, 40))]);
        var data = await File.ReadAllBytesAsync(directory["a.ieltspack"], TestContext.CancellationToken);
        for (var length = 0; length < data.Length; length++)
        {
            await File.WriteAllBytesAsync(directory["b.ieltspack"], data[..length], TestContext.CancellationToken);
            await Assert.ThrowsExactlyAsync<PackException>(() => PackReader.OpenAsync(directory["b.ieltspack"], TestContext.CancellationToken));
        }
    }

    /// <summary>An index with a valid checksum but malicious content.</summary>
    [TestMethod]
    public void ForgedIndexesAreRejected()
    {
        static PackEntry Entry(string path, long offset, long length) => new(path, PackEntryKind.Other, 0, offset, length);
        static void Parse(uint? count, params PackEntry[] entries)
        {
            byte[] data = [.. entries.SelectMany(entry => new PackIndex([entry]).Encode())];
            PackIndex.Parse(data, new PackHeader { IndexOffset = 1000, IndexLength = data.Length, FileLength = 1000 + data.Length, IndexCrc = Crc32.HashToUInt32(data), EntryCount = count ?? (uint)entries.Length, TailOffset = 64 });
        }
        static void Rejects(PackException expected, uint? count, params PackEntry[] entries) => Assert.AreEqual(expected, Assert.ThrowsExactly<PackException>(() => Parse(count, entries)));

        Parse(null, Entry("a", 64, 10), Entry("b", 80, 10));
        Rejects(PackException.Corrupted("overlapping entry: b"), null, Entry("a", 64, 32), Entry("b", 80, 10));
        Rejects(PackException.Corrupted("entry out of bounds: a"), null, Entry("a", 990, 20));
        // Read as unsigned numbers these are close to the largest one, so their sum overflows.
        Rejects(PackException.Corrupted("entry out of bounds: a"), null, Entry("a", -2, 10));
        Rejects(PackException.Corrupted("entry out of bounds: a"), null, Entry("a", 64, -2));
        Rejects(PackException.Corrupted("entry out of bounds: a"), null, Entry("a", 0, 10));
        Rejects(PackException.Corrupted("the index is not sorted by path"), null, Entry("b", 64, 1), Entry("a", 80, 1));
        Rejects(PackException.Corrupted("the index is not sorted by path"), null, Entry("a", 64, 1), Entry("a", 80, 1));
        Rejects(PackException.InvalidPath("../a"), null, Entry("../a", 64, 1));
        Rejects(PackException.Corrupted("the number of index entries is invalid"), uint.MaxValue, Entry("a", 64, 1));
        Rejects(PackException.Corrupted("there is extra data after the index"), 1, Entry("a", 64, 1), Entry("b", 80, 1));
    }

    [TestMethod]
    public void ForgedHeadersAreRejected()
    {
        static byte[] Change(int position, ulong value)
        {
            var data = new PackHeader { IndexOffset = 100, IndexLength = 24, FileLength = 124, IndexCrc = 0, EntryCount = 1, TailOffset = 64 }.Encode();
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(position), value);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(60), Crc32.HashToUInt32(data.AsSpan(0, 60)));
            return data;
        }
        PackHeader.Parse(Change(48, 64));
        foreach (var (position, value) in new (int, ulong)[] { (16, 99), (16, ulong.MaxValue - 23), (24, ulong.MaxValue), (32, 125), (32, ulong.MaxValue), (48, 63), (48, 101) })
        {
            Assert.AreEqual(PackException.Corrupted("an offset in the header is invalid"), Assert.ThrowsExactly<PackException>(() => PackHeader.Parse(Change(position, value))), $"{value} at {position}");
        }
    }

    [TestMethod]
    public void NewerMinorVersionStillOpens() =>
        Assert.AreEqual(9, PackHeader.Parse(new PackHeader { Minor = 9, IndexOffset = 64, IndexLength = 0, FileLength = 64, IndexCrc = 0, EntryCount = 0, TailOffset = 64 }.Encode()).Minor);

    /// <summary>In UTF-16 order the second path would come first.</summary>
    [TestMethod]
    public void PathsAreSortedByTheirBytes() =>
        CollectionAssert.AreEqual(new[] { "\uFFE5", "😀" }, new PackIndex([new("😀", PackEntryKind.Other, 0, 64, 0), new("\uFFE5", PackEntryKind.Other, 0, 64, 0)]).Entries.Select(entry => entry.Path).ToArray());
}
