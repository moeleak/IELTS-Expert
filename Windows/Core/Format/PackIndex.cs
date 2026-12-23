using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;

namespace IELTSExpert.Core.Format;

public enum PackEntryKind : byte
{
    Json = 0,
    Audio = 1,
    Image = 2,
    Other = 255,
}

public sealed record PackEntry(string Path, PackEntryKind Kind, uint Crc, long Offset, long Length)
{
    public long End => Offset + Length;

    /// <summary>Returns the content if it passes the CRC check.</summary>
    internal byte[] Verified(byte[] data) => data.LongLength == Length && Crc32.HashToUInt32(data) == Crc ? data : throw PackException.ChecksumMismatch(Path);
}

/// <summary>The table of entries, sorted by path in UTF-8 byte order.</summary>
public sealed class PackIndex
{
    private const int FixedRecordSize = 24;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly Dictionary<string, int> positions;

    public PackIndex(IEnumerable<PackEntry> entries)
    {
        Entries = [.. entries.Order(Comparer<PackEntry>.Create((a, b) => ComparePaths(a.Path, b.Path)))];
        positions = new Dictionary<string, int>(Entries.Count, StringComparer.Ordinal);
        for (var position = 0; position < Entries.Count; position++)
        {
            if (!positions.TryAdd(Entries[position].Path, position)) throw PackException.DuplicatePath(Entries[position].Path);
        }
    }

    public IReadOnlyList<PackEntry> Entries { get; }

    public PackEntry? this[string path] => PositionOf(path) is { } position ? Entries[position] : null;

    public int? PositionOf(string path) => positions.TryGetValue(path, out var position) ? position : null;

    public byte[] Encode()
    {
        using var data = new MemoryStream();
        Span<byte> record = stackalloc byte[FixedRecordSize];
        foreach (var entry in Entries)
        {
            var path = StrictUtf8.GetBytes(entry.Path);
            record[0] = (byte)entry.Kind;
            // Encoding: 0 means stored as is
            record[1] = 0;
            BinaryPrimitives.WriteUInt16LittleEndian(record[2..], (ushort)path.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(record[4..], entry.Crc);
            BinaryPrimitives.WriteInt64LittleEndian(record[8..], entry.Offset);
            BinaryPrimitives.WriteInt64LittleEndian(record[16..], entry.Length);
            data.Write(record);
            data.Write(path);
        }
        return data.ToArray();
    }

    public static PackIndex Parse(ReadOnlySpan<byte> data, PackHeader header)
    {
        if (data.Length != header.IndexLength || Crc32.HashToUInt32(data) != header.IndexCrc) throw PackException.Corrupted("the index checksum doesn’t match");
        if ((long)header.EntryCount * FixedRecordSize > header.IndexLength) throw PackException.Corrupted("the number of index entries is invalid");
        var entries = new List<PackEntry>((int)header.EntryCount);
        ReadOnlySpan<byte> lastPath = default;
        for (var count = 0; count < header.EntryCount; count++)
        {
            if (data.Length < FixedRecordSize) throw PackException.Corrupted("the data is truncated");
            var kind = Enum.IsDefined((PackEntryKind)data[0]) ? (PackEntryKind)data[0] : PackEntryKind.Other;
            var encoding = data[1];
            int pathLength = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
            var crc = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
            ulong offset = BinaryPrimitives.ReadUInt64LittleEndian(data[8..]), length = BinaryPrimitives.ReadUInt64LittleEndian(data[16..]);
            data = data[FixedRecordSize..];
            if (data.Length < pathLength) throw PackException.Corrupted("the data is truncated");
            var pathBytes = data[..pathLength];
            data = data[pathLength..];
            var path = Decode(pathBytes);
            if (encoding != 0) throw PackException.Corrupted($"unknown encoding {encoding}");
            Validate(path);
            var limit = (ulong)header.IndexOffset;
            if (offset < PackHeader.Size || offset > limit || length > limit - offset) throw PackException.Corrupted($"entry out of bounds: {path}");
            if (count > 0 && lastPath.SequenceCompareTo(pathBytes) >= 0) throw PackException.Corrupted("the index is not sorted by path");
            lastPath = pathBytes;
            entries.Add(new PackEntry(path, kind, crc, (long)offset, (long)length));
        }
        if (!data.IsEmpty) throw PackException.Corrupted("there is extra data after the index");

        long end = PackHeader.Size;
        foreach (var entry in entries.OrderBy(entry => entry.Offset).ThenBy(entry => entry.Length))
        {
            if (entry.Offset < end) throw PackException.Corrupted($"overlapping entry: {entry.Path}");
            end = entry.End;
        }
        return new PackIndex(entries);
    }

    /// <summary>Only relative paths are accepted, so that extracting never writes outside the destination.</summary>
    internal static void Validate(string path)
    {
        var isValid = path.Length > 0 && Encoding.UTF8.GetByteCount(path) <= 1024 && !path.Contains('\\', StringComparison.Ordinal) && !path.Contains('\0', StringComparison.Ordinal)
            && path.Split('/').All(part => part is not ("" or "." or ".."));
        if (!isValid) throw PackException.InvalidPath(path);
    }

    /// <summary>Strings in .NET compare by UTF-16 units, which is a different order for characters outside the basic plane.</summary>
    private static int ComparePaths(string a, string b) => Encoding.UTF8.GetBytes(a).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b));

    private static string Decode(ReadOnlySpan<byte> path)
    {
        try { return StrictUtf8.GetString(path); }
        catch (DecoderFallbackException) { throw PackException.Corrupted("an index path is not valid text"); }
    }
}
