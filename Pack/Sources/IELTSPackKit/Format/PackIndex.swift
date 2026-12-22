import Foundation

public struct PackEntry: Hashable, Sendable {
    public enum Kind: UInt8, Sendable {
        case json = 0, audio = 1, image = 2, other = 255
    }

    public let path: String
    public let kind: Kind
    public let crc: UInt32
    public let offset: UInt64
    public let length: UInt64

    public var range: Range<UInt64> { offset..<(offset + length) }
}

/// The table of entries, sorted by path in UTF-8 byte order.
public struct PackIndex: Sendable {
    static let fixedRecordSize = 24

    public let entries: [PackEntry]
    private let positions: [String: Int]

    public subscript(path: String) -> PackEntry? { positions[path].map { entries[$0] } }

    public func position(of path: String) -> Int? { positions[path] }

    init(entries: [PackEntry]) throws {
        let sorted = entries.sorted { $0.path.utf8.lexicographicallyPrecedes($1.path.utf8) }
        self.entries = sorted
        var positions = [String: Int](minimumCapacity: sorted.count)
        for (i, entry) in sorted.enumerated() {
            guard positions.updateValue(i, forKey: entry.path) == nil else { throw PackError.duplicatePath(entry.path) }
        }
        self.positions = positions
    }

    func encoded() -> Data {
        var data = Data()
        for entry in entries {
            data.append(entry.kind.rawValue)
            data.append(0) // Encoding: 0 means stored as is
            data.appendLittleEndian(UInt16(entry.path.utf8.count))
            data.appendLittleEndian(entry.crc)
            data.appendLittleEndian(entry.offset)
            data.appendLittleEndian(entry.length)
            data.append(contentsOf: entry.path.utf8)
        }
        return data
    }

    init(parsing data: Data, header: PackHeader) throws {
        guard UInt64(data.count) == header.indexLength, CRC32.checksum(data) == header.indexCRC else {
            throw PackError.corrupted("the index checksum doesn’t match")
        }
        guard UInt64(header.entryCount) * UInt64(Self.fixedRecordSize) <= header.indexLength else {
            throw PackError.corrupted("the number of index entries is invalid")
        }
        var reader = ByteReader(data)
        var parsed: [PackEntry] = []
        parsed.reserveCapacity(Int(header.entryCount))
        for _ in 0..<header.entryCount {
            let kind = PackEntry.Kind(rawValue: try reader.integer()) ?? .other
            let encoding: UInt8 = try reader.integer()
            let pathLength: UInt16 = try reader.integer()
            let crc: UInt32 = try reader.integer()
            let offset: UInt64 = try reader.integer()
            let length: UInt64 = try reader.integer()
            guard let path = String(validating: try reader.bytes(Int(pathLength)), as: UTF8.self) else {
                throw PackError.corrupted("an index path is not valid text")
            }
            guard encoding == 0 else { throw PackError.corrupted("unknown encoding \(encoding)") }
            try Self.validate(path: path)
            let (end, overflow) = offset.addingReportingOverflow(length)
            guard !overflow, offset >= UInt64(PackHeader.size), end <= header.indexOffset else {
                throw PackError.corrupted("entry out of bounds: \(path)")
            }
            if let last = parsed.last, !last.path.utf8.lexicographicallyPrecedes(path.utf8) {
                throw PackError.corrupted("the index is not sorted by path")
            }
            parsed.append(PackEntry(path: path, kind: kind, crc: crc, offset: offset, length: length))
        }
        guard reader.isAtEnd else { throw PackError.corrupted("there is extra data after the index") }

        var end = UInt64(PackHeader.size)
        for entry in parsed.sorted(by: { ($0.offset, $0.length) < ($1.offset, $1.length) }) {
            guard entry.offset >= end else { throw PackError.corrupted("overlapping entry: \(entry.path)") }
            end = entry.offset + entry.length
        }
        try self.init(entries: parsed)
    }

    /// Only relative paths are accepted, so that extracting never writes outside the destination.
    static func validate(path: String) throws {
        let parts = path.split(separator: "/", omittingEmptySubsequences: false)
        guard !path.isEmpty, path.utf8.count <= 1024, !path.contains("\\"), !path.contains("\0"),
              parts.allSatisfy({ !$0.isEmpty && $0 != "." && $0 != ".." })
        else { throw PackError.invalidPath(path) }
    }
}
