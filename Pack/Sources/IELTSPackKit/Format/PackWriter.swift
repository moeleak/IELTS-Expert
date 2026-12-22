import Foundation

/// Writes a pack sequentially to a temporary file; `finish` replaces the destination once everything succeeded.
public final class PackWriter {
    private let destination: URL
    private let temporary: URL
    private let handle: FileHandle
    private var position = UInt64(PackHeader.size)
    private var entries: [PackEntry] = []
    private var paths: Set<String> = []
    private var tailOffset: UInt64?
    private var finished = false

    public init(destination: URL) throws {
        self.destination = destination
        temporary = destination.deletingLastPathComponent()
            .appendingPathComponent(".\(destination.lastPathComponent).\(UUID().uuidString).tmp")
        guard FileManager.default.createFile(atPath: temporary.path, contents: nil) else {
            throw PackError.io("can’t create \(temporary.path)")
        }
        handle = try FileHandle(forWritingTo: temporary)
        try handle.write(contentsOf: Data(count: PackHeader.size))
    }

    deinit {
        try? handle.close()
        if !finished { try? FileManager.default.removeItem(at: temporary) }
    }

    public func add(_ data: Data, path: String, kind: PackEntry.Kind) throws {
        try PackIndex.validate(path: path)
        guard paths.insert(path).inserted else { throw PackError.duplicatePath(path) }
        let padding = Int((16 - position % 16) % 16)
        if padding > 0 { try handle.write(contentsOf: Data(count: padding)) }
        position += UInt64(padding)
        try handle.write(contentsOf: data)
        entries.append(PackEntry(path: path, kind: kind, crc: CRC32.checksum(data), offset: position, length: UInt64(data.count)))
        position += UInt64(data.count)
    }

    /// Entries added from now on belong to the tail, which the online edition downloads when opening a pack, so only add small files.
    public func beginTail() {
        if tailOffset == nil { tailOffset = position }
    }

    @discardableResult
    public func finish() throws -> PackHeader {
        beginTail()
        let index = try PackIndex(entries: entries).encoded()
        let header = PackHeader(
            indexOffset: position, indexLength: UInt64(index.count), fileLength: position + UInt64(index.count),
            indexCRC: CRC32.checksum(index), entryCount: UInt32(entries.count), tailOffset: tailOffset ?? position)
        try handle.write(contentsOf: index)
        try handle.seek(toOffset: 0)
        try handle.write(contentsOf: header.encoded())
        try handle.synchronize()
        try handle.close()
        guard rename(temporary.path, destination.path) == 0 else { throw PackError.io(String(cString: strerror(errno))) }
        finished = true
        return header
    }
}
