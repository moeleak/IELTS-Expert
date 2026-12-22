import Foundation
#if canImport(Darwin)
import Darwin
#elseif canImport(Glibc)
import Glibc
#endif

/// A minimal wrapper around a file descriptor. pread and pwrite don't move the file position, so they can run concurrently.
final class FileDescriptor: Sendable {
    private let fd: Int32

    init(path: String, flags: Int32) throws {
        fd = open(path, flags | O_CLOEXEC, 0o644)
        guard fd >= 0 else { throw Self.error(path) }
    }

    deinit { close(fd) }

    func size() throws -> UInt64 {
        var info = stat()
        guard fstat(fd, &info) == 0 else { throw Self.error() }
        return UInt64(info.st_size)
    }

    func resize(to length: UInt64) throws {
        guard ftruncate(fd, off_t(length)) == 0 else { throw Self.error() }
    }

    func read(at offset: UInt64, count: Int) throws -> Data {
        guard count > 0 else { return Data() }
        var data = Data(count: count)
        try data.withUnsafeMutableBytes { buffer in
            var done = 0
            while done < count {
                let n = pread(fd, buffer.baseAddress! + done, count - done, off_t(offset) + off_t(done))
                if n < 0 {
                    if errno == EINTR { continue }
                    throw Self.error()
                }
                guard n > 0 else { throw PackError.corrupted("the data is truncated") }
                done += n
            }
        }
        return data
    }

    func write(_ data: Data, at offset: UInt64) throws {
        try data.withUnsafeBytes { buffer in
            var done = 0
            while done < buffer.count {
                let n = pwrite(fd, buffer.baseAddress! + done, buffer.count - done, off_t(offset) + off_t(done))
                if n < 0 {
                    if errno == EINTR { continue }
                    throw Self.error()
                }
                done += n
            }
        }
    }

    private static func error(_ context: String = "") -> PackError {
        let reason = String(cString: strerror(errno))
        return .io(context.isEmpty ? reason : "\(reason) (\(context))")
    }
}
