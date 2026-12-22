import Foundation

/// The first 64 bytes of the file, all little-endian. See Pack/FORMAT.md for the layout.
public struct PackHeader: Equatable, Sendable {
    public static let size = 64
    public static let magic = Data("IELTSPAK".utf8)
    public static let currentMajor: UInt16 = 1
    public static let currentMinor: UInt16 = 0
    /// The index only holds paths and offsets and is far smaller than this; a larger value means the header is damaged.
    static let maximumIndexLength: UInt64 = 64 << 20

    public var major: UInt16 = Self.currentMajor
    public var minor: UInt16 = Self.currentMinor
    public var flags: UInt32 = 0
    public var indexOffset: UInt64
    public var indexLength: UInt64
    public var fileLength: UInt64
    public var indexCRC: UInt32
    public var entryCount: UInt32
    /// From here to the end come the catalog, manifest and index, which are fetched in one request when the pack is online.
    public var tailOffset: UInt64

    func encoded() -> Data {
        var data = Self.magic
        data.appendLittleEndian(major)
        data.appendLittleEndian(minor)
        data.appendLittleEndian(flags)
        data.appendLittleEndian(indexOffset)
        data.appendLittleEndian(indexLength)
        data.appendLittleEndian(fileLength)
        data.appendLittleEndian(indexCRC)
        data.appendLittleEndian(entryCount)
        data.appendLittleEndian(tailOffset)
        data.appendLittleEndian(UInt32(0))
        data.appendLittleEndian(CRC32.checksum(data))
        return data
    }

    init(indexOffset: UInt64, indexLength: UInt64, fileLength: UInt64, indexCRC: UInt32, entryCount: UInt32, tailOffset: UInt64) {
        self.indexOffset = indexOffset
        self.indexLength = indexLength
        self.fileLength = fileLength
        self.indexCRC = indexCRC
        self.entryCount = entryCount
        self.tailOffset = tailOffset
    }

    public init(parsing data: Data) throws {
        guard data.count >= Self.magic.count, data.prefix(Self.magic.count) == Self.magic else { throw PackError.notAPack }
        guard data.count >= Self.size else { throw PackError.corrupted("the header is incomplete") }
        let raw = Data(data.prefix(Self.size))
        var reader = ByteReader(raw)
        _ = try reader.bytes(Self.magic.count)
        major = try reader.integer()
        minor = try reader.integer()
        // Check the version first: an incompatible format may have a different header, which must not be reported as damage.
        guard major == Self.currentMajor else { throw PackError.unsupportedVersion(major: Int(major), minor: Int(minor)) }
        flags = try reader.integer()
        indexOffset = try reader.integer()
        indexLength = try reader.integer()
        fileLength = try reader.integer()
        indexCRC = try reader.integer()
        entryCount = try reader.integer()
        tailOffset = try reader.integer()
        _ = try reader.integer(UInt32.self)
        let checksum: UInt32 = try reader.integer()
        guard CRC32.checksum(raw.prefix(Self.size - 4)) == checksum else { throw PackError.corrupted("the header checksum doesn’t match") }

        let (end, overflow) = indexOffset.addingReportingOverflow(indexLength)
        guard !overflow, end == fileLength, indexLength <= Self.maximumIndexLength,
              tailOffset >= UInt64(Self.size), tailOffset <= indexOffset
        else { throw PackError.corrupted("an offset in the header is invalid") }
    }
}
