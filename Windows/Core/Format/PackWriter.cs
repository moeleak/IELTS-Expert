using System.IO.Hashing;
using IELTSExpert.Core.Source;

namespace IELTSExpert.Core.Format;

/// <summary>Writes a pack for tests. Question packs are built by the command line tool in Pack/.</summary>
internal sealed class PackWriter : IDisposable
{
    private readonly string destination;
    private readonly string temporary;
    private readonly FileStream stream;
    private readonly List<PackEntry> entries = [];
    private readonly HashSet<string> paths = new(StringComparer.Ordinal);
    private long? tailOffset;

    public PackWriter(string destination)
    {
        this.destination = destination;
        temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
        stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);
        stream.Write(new byte[PackHeader.Size]);
    }

    public void Add(byte[] data, string path, PackEntryKind kind)
    {
        PackIndex.Validate(path);
        if (!paths.Add(path)) throw PackException.DuplicatePath(path);
        stream.Write(new byte[(16 - stream.Position % 16) % 16]);
        entries.Add(new PackEntry(path, kind, Crc32.HashToUInt32(data), stream.Position, data.Length));
        stream.Write(data);
    }

    /// <summary>Entries added from now on belong to the tail, which is downloaded when opening an online pack.</summary>
    public void BeginTail() => tailOffset ??= stream.Position;

    public PackHeader Finish()
    {
        BeginTail();
        var index = new PackIndex(entries).Encode();
        var header = new PackHeader
        {
            IndexOffset = stream.Position,
            IndexLength = index.Length,
            FileLength = stream.Position + index.Length,
            IndexCrc = Crc32.HashToUInt32(index),
            EntryCount = (uint)entries.Count,
            TailOffset = tailOffset!.Value,
        };
        stream.Write(index);
        stream.Position = 0;
        stream.Write(header.Encode());
        stream.Dispose();
        Files.Move(temporary, destination);
        return header;
    }

    /// <summary>Without <see cref="Finish"/> nothing is left behind.</summary>
    public void Dispose()
    {
        stream.Dispose();
        Files.TryDelete(temporary);
    }
}
