using System.Buffers.Binary;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Tests.Format;

/// <summary>Every test uses its own temporary directory.</summary>
public sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("ieltspack-").FullName;

    public string this[string name] => System.IO.Path.Combine(Path, name);

    public IEnumerable<string> Files => Directory.EnumerateFiles(Path).Select(file => System.IO.Path.GetFileName(file)).Order(StringComparer.Ordinal);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

internal static class Sample
{
    public const string PackID = "test.pack";

    public static readonly Catalog Catalog = new() { Albums = [], Exams = [], Writing = [], Spelling = [], Recall = [] };

    /// <summary>The media depends on a seed, to create a new version where some of the content changed.</summary>
    public static byte[] Media(int seed, int count)
    {
        // Repeats a 4 KB pseudo-random block with its number at the start, so that every block differs.
        var block = new byte[4096];
        new Random(seed).NextBytes(block);
        var data = new byte[count];
        for (var offset = 0; offset < count; offset += block.Length)
        {
            BinaryPrimitives.WriteInt32LittleEndian(block, offset);
            block.AsSpan(0, Math.Min(block.Length, count - offset)).CopyTo(data.AsSpan(offset));
        }
        return data;
    }

    public static PackHeader Write(string file, string version = "1", IEnumerable<(string Path, byte[] Data)>? media = null, byte[]? catalog = null)
    {
        using var writer = new PackWriter(file);
        foreach (var (path, data) in media ?? [("media/a.mp3", Media(1, 5000)), ("media/b.png", Media(2, 33))]) writer.Add(data, path, PackEntryKind.Audio);
        writer.BeginTail();
        writer.Add(catalog ?? CoreJson.Write(Catalog), PackPath.Catalog, PackEntryKind.Json);
        var counts = new PackCounts { Listening = 0, Reading = 0, Writing = 0, Spelling = 0, Recall = 0, Questions = 0, Media = 0 };
        writer.Add(CoreJson.Write(new PackManifest { PackID = PackID, ContentVersion = version, SchemaVersion = 1, Title = "Test", CreatedAt = "", Counts = counts }), PackPath.Manifest, PackEntryKind.Json);
        return writer.Finish();
    }
}
