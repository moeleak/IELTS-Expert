import Foundation
#if canImport(Glibc)
import Glibc
#endif

public struct DownloadProgress: Hashable, Sendable {
    public var received: UInt64
    public var total: UInt64
    public var fraction: Double { total == 0 ? 1 : min(1, Double(received) / Double(total)) }

    public init(received: UInt64, total: UInt64) {
        self.received = received
        self.total = total
    }
}

/// Reads from the bucket on demand. Downloaded entries go into a sparse file as large as the pack, which becomes a complete pack once everything is there.
public actor RemotePackSource: PackSource {
    static let partialSuffix = ".partial"
    static let ledgerSuffix = ".have"
    private static let chunkSize: UInt64 = 8 << 20
    private static let parallelDownloads = 3

    public nonisolated let url: URL
    nonisolated let header: PackHeader
    private let directory: URL
    private let fetcher: any HTTPFetching
    private let retryDelay: Duration
    private let index: PackIndex
    private let file: FileDescriptor
    /// A copy of the header, followed by one byte per entry: 1 means written.
    private let ledger: FileDescriptor
    private var present: [Bool]

    private init(url: URL, directory: URL, fetcher: any HTTPFetching, retryDelay: Duration, header: PackHeader, index: PackIndex, file: FileDescriptor, ledger: FileDescriptor, present: [Bool]) {
        self.url = url
        self.directory = directory
        self.fetcher = fetcher
        self.retryDelay = retryDelay
        self.header = header
        self.index = index
        self.file = file
        self.ledger = ledger
        self.present = present
    }

    /// Opens without the network when there is a cache; otherwise downloads the header and tail.
    public static func open(url: URL, directory: URL, fetcher: any HTTPFetching, retryDelay: Duration = .milliseconds(500)) async throws -> RemotePackSource {
        let name = url.lastPathComponent
        if let cache = try? LocalCache(name: name, directory: directory) {
            return RemotePackSource(url: url, directory: directory, fetcher: fetcher, retryDelay: retryDelay, header: cache.header, index: cache.index, file: cache.file, ledger: try cache.openLedger(), present: cache.present)
        }

        let head = try await retrying(delay: retryDelay) {
            try await fetcher.fetch(url, range: 0..<UInt64(PackHeader.size), total: nil, progress: { _ in })
        }
        let header = try PackHeader(parsing: head)
        let tail = try await retrying(delay: retryDelay) {
            try await fetcher.fetch(url, range: header.tailOffset..<header.fileLength, total: header.fileLength, progress: { _ in })
        }
        let index = try PackIndex(parsing: tail.suffix(Int(header.indexLength)), header: header)
        let present = index.entries.map { $0.offset >= header.tailOffset }

        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let partial = directory.appendingPathComponent(name + partialSuffix)
        let ledgerURL = directory.appendingPathComponent(name + ledgerSuffix)
        let file = try FileDescriptor(path: partial.path, flags: O_RDWR | O_CREAT | O_TRUNC)
        try file.resize(to: header.fileLength)
        try file.write(head, at: 0)
        try file.write(tail, at: header.tailOffset)
        let ledger = try FileDescriptor(path: ledgerURL.path, flags: O_RDWR | O_CREAT | O_TRUNC)
        try ledger.write(head + Data(present.map { $0 ? 1 : 0 }), at: 0)
        return RemotePackSource(url: url, directory: directory, fetcher: fetcher, retryDelay: retryDelay, header: header, index: index, file: file, ledger: ledger, present: present)
    }

    // MARK: Reading

    public nonisolated func length() -> UInt64 { header.fileLength }

    public func read(_ range: Range<UInt64>) async throws -> Data {
        if range.upperBound <= UInt64(PackHeader.size) || range.lowerBound >= header.tailOffset {
            guard range.upperBound <= header.fileLength else { throw PackError.corrupted("the data is truncated") }
            return try file.read(at: range.lowerBound, count: Int(range.upperBound - range.lowerBound))
        }
        return try await fetcher.fetch(url, range: range, total: header.fileLength, progress: { _ in })
    }

    public func load(_ entry: PackEntry) async throws -> Data {
        guard let position = index.position(of: entry.path) else { throw PackError.entryNotFound(entry.path) }
        if present[position] {
            // A power failure may save the ledger before the data; an entry with a wrong CRC counts as not downloaded.
            if let data = try? entry.verified(try file.read(at: entry.offset, count: Int(entry.length))) { return data }
            try mark(position, present: false)
        }
        try await download(Chunk(positions: [position], range: entry.range), meter: nil)
        return try file.read(at: entry.offset, count: Int(entry.length))
    }

    // MARK: Downloading

    public func isAvailable(_ paths: [String]) -> Bool {
        paths.allSatisfy { index.position(of: $0).map { present[$0] } ?? false }
    }

    /// Checks several groups of paths at once and returns those fully downloaded, for the library list.
    public func available(among groups: [String: [String]]) -> Set<String> {
        Set(groups.filter { isAvailable($0.value) }.keys)
    }

    public var downloadedBytes: UInt64 { zip(index.entries, present).reduce(0) { $1.1 ? $0 + $1.0.length : $0 } }
    public var missingBytes: UInt64 { zip(index.entries, present).reduce(0) { $1.1 ? $0 : $0 + $1.0.length } }

    /// Downloads the given entries in advance, such as the JSON and audio of a unit.
    public func prepare(_ paths: [String], progress: @escaping @Sendable (DownloadProgress) -> Void = { _ in }) async throws {
        try await download(positions: try paths.map {
            guard let position = index.position(of: $0) else { throw PackError.entryNotFound($0) }
            return position
        }, progress: progress)
    }

    /// Downloads everything else. Cancelling the task pauses it; calling again resumes.
    public func downloadAll(progress: @escaping @Sendable (DownloadProgress) -> Void = { _ in }) async throws {
        try await download(positions: Array(index.entries.indices), progress: progress)
    }

    /// Copies unchanged entries from the cache of an older version.
    func reuse(from old: LocalCache) throws {
        for (position, entry) in index.entries.enumerated() where !present[position] {
            guard let other = old.index.position(of: entry.path), old.present[other] else { continue }
            let candidate = old.index.entries[other]
            guard candidate.crc == entry.crc, candidate.length == entry.length,
                  let data = try? entry.verified(try old.file.read(at: candidate.offset, count: Int(candidate.length)))
            else { continue }
            try store(data, position: position)
        }
        try promoteIfComplete()
    }

    private struct Chunk: Sendable {
        var positions: [Int]
        var range: Range<UInt64>
    }

    /// Neighbouring small files are merged into one request.
    private func chunks(for positions: [Int]) -> [Chunk] {
        var result: [Chunk] = []
        for position in positions.sorted(by: { index.entries[$0].offset < index.entries[$1].offset }) {
            let range = index.entries[position].range
            if var last = result.last, range.lowerBound - last.range.upperBound < 16,
               range.upperBound - last.range.lowerBound <= Self.chunkSize {
                last.positions.append(position)
                last.range = last.range.lowerBound..<range.upperBound
                result[result.count - 1] = last
            } else {
                result.append(Chunk(positions: [position], range: range))
            }
        }
        return result
    }

    private func download(positions: [Int], progress: @escaping @Sendable (DownloadProgress) -> Void) async throws {
        let missing = Set(positions).filter { !present[$0] }
        let chunks = chunks(for: Array(missing))
        let meter = Meter(total: chunks.reduce(0) { $0 + $1.range.upperBound - $1.range.lowerBound }, report: progress)
        meter.start()
        try await withThrowingTaskGroup(of: Void.self) { group in
            var remaining = chunks.makeIterator()
            for _ in 0..<Self.parallelDownloads {
                if let chunk = remaining.next() { group.addTask { try await self.download(chunk, meter: meter) } }
            }
            while try await group.next() != nil {
                if let chunk = remaining.next() { group.addTask { try await self.download(chunk, meter: meter) } }
            }
        }
    }

    private func download(_ chunk: Chunk, meter: Meter?) async throws {
        let id = chunk.range.lowerBound
        if chunk.positions.allSatisfy({ present[$0] }) {
            meter?.update(id, bytes: Int(chunk.range.upperBound - chunk.range.lowerBound))
            return
        }
        let (url, total, fetcher, entries) = (url, header.fileLength, fetcher, chunk.positions.map { index.entries[$0] })
        let pieces = try await Self.retrying(delay: retryDelay) {
            let data = try await fetcher.fetch(url, range: chunk.range, total: total) { meter?.update(id, bytes: $0) }
            return try entries.map { entry in
                let start = data.startIndex + Int(entry.offset - chunk.range.lowerBound)
                return try entry.verified(data[start..<(start + Int(entry.length))])
            }
        }
        for (position, piece) in zip(chunk.positions, pieces) { try store(piece, position: position) }
        try promoteIfComplete()
    }

    private func store(_ data: Data, position: Int) throws {
        try file.write(data, at: index.entries[position].offset)
        try mark(position, present: true)
    }

    private func mark(_ position: Int, present value: Bool) throws {
        try ledger.write(Data([value ? 1 : 0]), at: UInt64(PackHeader.size + position))
        present[position] = value
    }

    private func promoteIfComplete() throws {
        guard present.allSatisfy({ $0 }) else { return }
        let base = directory.appendingPathComponent(url.lastPathComponent).path
        // An open descriptor stays valid after the rename. With concurrent downloads two tasks can get here, and the second doesn't find the file.
        guard rename(base + Self.partialSuffix, base) == 0 || errno == ENOENT else { throw PackError.io(String(cString: strerror(errno))) }
        try? FileManager.default.removeItem(atPath: base + Self.ledgerSuffix)
    }

    /// Retries brief network problems and corrupted transfers up to three times.
    private static func retrying<T: Sendable>(delay: Duration, _ operation: @Sendable () async throws -> T) async throws -> T {
        for attempt in 0..<3 {
            do {
                return try await operation()
            } catch let error as PackError {
                switch error {
                case .network, .checksumMismatch, .http(status: 429), .http(status: 500...599): break
                default: throw error
                }
                try await Task.sleep(for: delay * (1 << attempt))
            }
        }
        return try await operation()
    }
}

/// Adds up the progress of parallel requests.
private final class Meter: @unchecked Sendable {
    private let lock = NSLock()
    private let total: UInt64
    private let report: @Sendable (DownloadProgress) -> Void
    private var received: [UInt64: Int] = [:]
    private var sum = 0

    init(total: UInt64, report: @escaping @Sendable (DownloadProgress) -> Void) {
        self.total = total
        self.report = report
    }

    func start() { report(DownloadProgress(received: 0, total: total)) }

    func update(_ id: UInt64, bytes: Int) {
        let value = lock.withLock { () -> UInt64 in
            sum += bytes - (received.updateValue(bytes, forKey: id) ?? 0)
            return UInt64(max(0, sum))
        }
        report(DownloadProgress(received: value, total: total))
    }
}

/// A cache on disk, holding a complete or a partially downloaded pack.
struct LocalCache {
    let header: PackHeader
    let index: PackIndex
    let file: FileDescriptor
    let present: [Bool]
    private let ledgerPath: String

    init(name: String, directory: URL) throws {
        let base = directory.appendingPathComponent(name).path
        ledgerPath = base + RemotePackSource.ledgerSuffix
        let isComplete = FileManager.default.fileExists(atPath: base)
        file = try FileDescriptor(path: isComplete ? base : base + RemotePackSource.partialSuffix, flags: isComplete ? O_RDONLY : O_RDWR)
        header = try PackHeader(parsing: try file.read(at: 0, count: PackHeader.size))
        guard try file.size() == header.fileLength else { throw PackError.corrupted("the cache has the wrong length") }
        index = try PackIndex(parsing: try file.read(at: header.indexOffset, count: Int(header.indexLength)), header: header)
        if isComplete {
            present = Array(repeating: true, count: index.entries.count)
        } else {
            let ledger = try FileDescriptor(path: ledgerPath, flags: O_RDONLY)
            guard try ledger.read(at: 0, count: PackHeader.size) == header.encoded() else { throw PackError.corrupted("the cache doesn’t belong to this question pack") }
            present = try ledger.read(at: UInt64(PackHeader.size), count: index.entries.count).map { $0 == 1 }
        }
    }

    func openLedger() throws -> FileDescriptor { try FileDescriptor(path: ledgerPath, flags: O_RDWR) }
}
