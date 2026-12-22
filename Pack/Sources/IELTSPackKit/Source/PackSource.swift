import Foundation

/// 题库包的字节来源：本地文件或存储桶。
public protocol PackSource: Sendable {
    func length() async throws -> UInt64
    func read(_ range: Range<UInt64>) async throws -> Data
    /// 读取一个条目并校验 CRC。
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
