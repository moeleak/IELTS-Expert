import Foundation

/// Where the bytes of a pack come from: a local file or the bucket.
public protocol PackSource: Sendable {
    func length() async throws -> UInt64
    func read(_ range: Range<UInt64>) async throws -> Data
    /// Reads an entry and checks its CRC.
    func load(_ entry: PackEntry) async throws -> Data
}

extension PackSource {
    public func load(_ entry: PackEntry) async throws -> Data {
        try entry.verified(try await read(entry.range))
    }
}

extension PackEntry {
    func verified(_ data: Data) throws -> Data {
        guard UInt64(data.count) == length, CRC32.checksum(data) == crc else { throw PackError.checksumMismatch(path: path) }
        return data
    }
}
