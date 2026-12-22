import Foundation

/// 文件开头固定 64 字节，全部为小端序。布局见 Pack/FORMAT.md。
public struct PackHeader: Equatable, Sendable {
    public static let size = 64
    public static let magic = Data("IELTSPAK".utf8)
    public static let currentMajor: UInt16 = 1
    public static let currentMinor: UInt16 = 0
    /// 索引只含路径和偏移，远小于此值；更大说明文件头已损坏。
    static let maximumIndexLength: UInt64 = 64 << 20

    public var major: UInt16 = Self.currentMajor
    public var minor: UInt16 = Self.currentMinor
    public var flags: UInt32 = 0
    public var indexOffset: UInt64
    public var indexLength: UInt64
    public var fileLength: UInt64
    public var indexCRC: UInt32
    public var entryCount: UInt32
    /// 从这里到文件尾依次是 catalog、manifest 和索引，在线版一次请求即可取回。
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
        guard data.count >= Self.size else { throw PackError.corrupted("文件头不完整") }
        let raw = Data(data.prefix(Self.size))
        var reader = ByteReader(raw)
        _ = try reader.bytes(Self.magic.count)
        major = try reader.integer()
        minor = try reader.integer()
        // 先判断版本：不兼容的新格式可能连头部布局都不同，不应报成“损坏”。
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
        guard CRC32.checksum(raw.prefix(Self.size - 4)) == checksum else { throw PackError.corrupted("文件头校验失败") }

        let (end, overflow) = indexOffset.addingReportingOverflow(indexLength)
        guard !overflow, end == fileLength, indexLength <= Self.maximumIndexLength,
              tailOffset >= UInt64(Self.size), tailOffset <= indexOffset
        else { throw PackError.corrupted("文件头中的位置无效") }
    }
}
