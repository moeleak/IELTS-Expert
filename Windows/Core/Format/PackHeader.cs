using System.Buffers.Binary;
using System.IO.Hashing;

namespace IELTSExpert.Core.Format;

/// <summary>The first 64 bytes of the file, all little-endian. See Pack/FORMAT.md for the layout.</summary>
public sealed record PackHeader
{
    public const int Size = 64;
    public const ushort CurrentMajor = 1;
    public const ushort CurrentMinor = 0;

    /// <summary>The index only holds paths and offsets and is far smaller than this; a larger value means the header is damaged.</summary>
    private const ulong MaximumIndexLength = 64 << 20;

    public ushort Minor { get; init; } = CurrentMinor;
    public uint Flags { get; init; }
    public required long IndexOffset { get; init; }
    public required long IndexLength { get; init; }
    public required long FileLength { get; init; }
    public required uint IndexCrc { get; init; }
    public required uint EntryCount { get; init; }

    /// <summary>From here to the end come the catalog, manifest and index, which are fetched in one request when the pack is online.</summary>
    public required long TailOffset { get; init; }

    private static ReadOnlySpan<byte> Magic => "IELTSPAK"u8;

    public byte[] Encode()
    {
        var data = new byte[Size];
        Magic.CopyTo(data);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), CurrentMajor);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), Minor);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), Flags);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(16), IndexOffset);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(24), IndexLength);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(32), FileLength);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(40), IndexCrc);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(44), EntryCount);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(48), TailOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(60), Crc32.HashToUInt32(data.AsSpan(0, 60)));
        return data;
    }

    public static PackHeader Parse(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith(Magic)) throw PackException.NotAPack();
        if (data.Length < Size) throw PackException.Corrupted("the header is incomplete");
        var major = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        var minor = BinaryPrimitives.ReadUInt16LittleEndian(data[10..]);
        // Check the version first: an incompatible format may have a different header, which must not be reported as damage.
        if (major != CurrentMajor) throw PackException.UnsupportedVersion(major, minor);
        if (Crc32.HashToUInt32(data[..60]) != BinaryPrimitives.ReadUInt32LittleEndian(data[60..])) throw PackException.Corrupted("the header checksum doesn’t match");

        ulong indexOffset = BinaryPrimitives.ReadUInt64LittleEndian(data[16..]), indexLength = BinaryPrimitives.ReadUInt64LittleEndian(data[24..]);
        ulong fileLength = BinaryPrimitives.ReadUInt64LittleEndian(data[32..]), tailOffset = BinaryPrimitives.ReadUInt64LittleEndian(data[48..]);
        // No file is longer than Int64.MaxValue, so all sums below fit.
        if (fileLength > long.MaxValue || indexLength > MaximumIndexLength || indexOffset > fileLength || indexOffset + indexLength != fileLength || tailOffset < Size || tailOffset > indexOffset)
        {
            throw PackException.Corrupted("an offset in the header is invalid");
        }
        return new PackHeader
        {
            Minor = minor,
            Flags = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]),
            IndexOffset = (long)indexOffset,
            IndexLength = (long)indexLength,
            FileLength = (long)fileLength,
            IndexCrc = BinaryPrimitives.ReadUInt32LittleEndian(data[40..]),
            EntryCount = BinaryPrimitives.ReadUInt32LittleEndian(data[44..]),
            TailOffset = (long)tailOffset,
        };
    }
}
