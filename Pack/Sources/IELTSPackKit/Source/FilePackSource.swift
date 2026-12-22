import Foundation
#if canImport(Glibc)
import Glibc
#endif

public final class FilePackSource: PackSource {
    public let url: URL
    private let file: FileDescriptor
    private let size: UInt64

    public init(url: URL) throws {
        self.url = url
        file = try FileDescriptor(path: url.path, flags: O_RDONLY)
        size = try file.size()
    }

    public func length() -> UInt64 { size }

    public func read(_ range: Range<UInt64>) throws -> Data {
        guard range.upperBound <= size else {
            throw size < UInt64(PackHeader.size) ? PackError.notAPack : PackError.corrupted("the data is truncated")
        }
        return try file.read(at: range.lowerBound, count: Int(range.upperBound - range.lowerBound))
    }
}
