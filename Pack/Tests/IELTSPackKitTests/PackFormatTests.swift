import Foundation
import Testing
@testable import IELTSPackKit

/// Every test uses its own temporary directory.
final class TemporaryDirectory {
    let url: URL
    init() throws {
        url = FileManager.default.temporaryDirectory.appendingPathComponent("ieltspack-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
    }
    deinit { try? FileManager.default.removeItem(at: url) }
}

enum Sample {
    static let packID = "test.pack"

    /// The media depends on a seed, to create a new version where some of the content changed.
    static func media(_ seed: Int, count: Int) -> Data {
        // Repeats a 4 KB pseudo-random block with its number at the start, so that every block differs.
        var state = UInt64(truncatingIfNeeded: seed) &* 0x9E37_79B9_7F4A_7C15 | 1
        var block = Data()
        for _ in 0..<512 {
            state = state &* 6_364_136_223_846_793_005 &+ 1_442_695_040_888_963_407
            block.appendLittleEndian(state)
        }
        var data = Data(capacity: count + block.count)
        while data.count < count {
            block.replaceSubrange(0..<4, with: withUnsafeBytes(of: UInt32(data.count).littleEndian) { Data($0) })
            data.append(block)
        }
        return Data(data.prefix(count))
    }

    static let catalog = Catalog(albums: [], exams: [], writing: [], spelling: [], recall: [], introAudio: nil, outroAudio: nil)

    @discardableResult
    static func write(to url: URL, version: String = "1", media: [(String, Data)] = [("media/a.mp3", media(1, count: 5000)), ("media/b.png", media(2, count: 33))]) throws -> PackHeader {
        let writer = try PackWriter(destination: url)
        for (path, data) in media { try writer.add(data, path: path, kind: .audio) }
        writer.beginTail()
        try writer.add(try JSONEncoder().encode(catalog), path: PackPath.catalog, kind: .json)
        try writer.add(try JSONEncoder().encode(PackManifest(packID: packID, contentVersion: version, title: "Test", createdAt: "", counts: .init())), path: PackPath.manifest, kind: .json)
        return try writer.finish()
    }
}

@Suite struct PackFormatTests {
    @Test func crcMatchesKnownVectors() {
        #expect(CRC32.checksum(Data("123456789".utf8)) == 0xCBF4_3926)
        #expect(CRC32.checksum(Data()) == 0)
        let data = Sample.media(9, count: 1003)
        var pieces = CRC32()
        pieces.update(data.prefix(5))
        pieces.update(data.dropFirst(5))
        #expect(pieces.value == CRC32.checksum(data))
    }

    @Test func roundTrip() async throws {
        let directory = try TemporaryDirectory()
        let url = directory.url.appendingPathComponent("a.ieltspack")
        let header = try Sample.write(to: url, version: "7")
        let reader = try await PackReader(contentsOf: url)
        #expect(reader.header == header)
        #expect(reader.manifest.contentVersion == "7")
        #expect(try await reader.data(at: "media/a.mp3") == Sample.media(1, count: 5000))
        #expect(try await reader.data(at: "media/b.png") == Sample.media(2, count: 33))
        #expect(reader.index.entries.allSatisfy { $0.offset % 16 == 0 })
        #expect(reader.index[PackPath.catalog]!.offset >= header.tailOffset)
        await #expect(throws: PackError.entryNotFound("nope")) { try await reader.data(at: "nope") }
        #expect(try FileManager.default.contentsOfDirectory(atPath: directory.url.path) == ["a.ieltspack"])
    }

    @Test func abandonedWriterLeavesNothingBehind() throws {
        let directory = try TemporaryDirectory()
        do {
            let writer = try PackWriter(destination: directory.url.appendingPathComponent("a.ieltspack"))
            try writer.add(Data([1]), path: "x", kind: .other)
        }
        #expect(try FileManager.default.contentsOfDirectory(atPath: directory.url.path).isEmpty)
    }

    @Test(arguments: ["", "/etc/passwd", "../x", "a/../b", "a//b", "a/./b", "a\\b", "a/"])
    func rejectsUnsafePaths(path: String) throws {
        let directory = try TemporaryDirectory()
        let writer = try PackWriter(destination: directory.url.appendingPathComponent("a.ieltspack"))
        #expect(throws: PackError.invalidPath(path)) { try writer.add(Data(), path: path, kind: .other) }
    }

    @Test func rejectsDuplicatePaths() throws {
        let directory = try TemporaryDirectory()
        let writer = try PackWriter(destination: directory.url.appendingPathComponent("a.ieltspack"))
        try writer.add(Data(), path: "x", kind: .other)
        #expect(throws: PackError.duplicatePath("x")) { try writer.add(Data(), path: "x", kind: .other) }
    }

    /// Changes the file, opens it again and returns the error.
    private func errorAfter(_ change: (inout Data) -> Void) async throws -> PackError? {
        let directory = try TemporaryDirectory()
        let url = directory.url.appendingPathComponent("a.ieltspack")
        try Sample.write(to: url)
        var data = try Data(contentsOf: url)
        change(&data)
        try data.write(to: url)
        do {
            let reader = try await PackReader(contentsOf: url)
            _ = try await reader.data(at: "media/a.mp3")
            return nil
        } catch { return error as? PackError }
    }

    @Test func detectsDamage() async throws {
        #expect(try await errorAfter { _ in } == nil)
        #expect(try await errorAfter { $0 = Data("hello".utf8) } == .notAPack)
        #expect(try await errorAfter { $0 = Data(repeating: 0, count: 500) } == .notAPack)
        #expect(try await errorAfter { $0[8] = 2 } == .unsupportedVersion(major: 2, minor: 0))
        #expect(try await errorAfter { $0[20] ^= 1 } == .corrupted("the header checksum doesn’t match"))
        #expect(try await errorAfter { $0[100] ^= 1 } == .checksumMismatch(path: "media/a.mp3"))
        #expect(try await errorAfter { $0[$0.count - 3] ^= 1 } == .corrupted("the index checksum doesn’t match"))
        #expect(try await errorAfter { $0.append(0) } != nil)
    }

    @Test func everyTruncationIsAnErrorNotACrash() async throws {
        let directory = try TemporaryDirectory()
        let url = directory.url.appendingPathComponent("a.ieltspack")
        try Sample.write(to: url, media: [("media/a.mp3", Sample.media(1, count: 40))])
        let data = try Data(contentsOf: url)
        for length in 0..<data.count {
            try data.prefix(length).write(to: url)
            await #expect(throws: PackError.self) { try await PackReader(contentsOf: url) }
        }
    }

    /// An index with a valid checksum but malicious content.
    @Test func rejectsForgedIndexes() throws {
        func parse(_ entries: [PackEntry], count: UInt32? = nil, dataEnd: UInt64 = 1000) throws {
            var data = Data()
            for entry in entries { data += try PackIndex(entries: [entry]).encoded() }
            let header = PackHeader(indexOffset: dataEnd, indexLength: UInt64(data.count), fileLength: dataEnd + UInt64(data.count), indexCRC: CRC32.checksum(data), entryCount: count ?? UInt32(entries.count), tailOffset: 64)
            _ = try PackIndex(parsing: data, header: header)
        }
        func entry(_ path: String, _ offset: UInt64, _ length: UInt64) -> PackEntry { .init(path: path, kind: .other, crc: 0, offset: offset, length: length) }
        try parse([entry("a", 64, 10), entry("b", 80, 10)])
        #expect(throws: PackError.corrupted("overlapping entry: b")) { try parse([entry("a", 64, 32), entry("b", 80, 10)]) }
        #expect(throws: PackError.corrupted("entry out of bounds: a")) { try parse([entry("a", 990, 20)]) }
        #expect(throws: PackError.corrupted("entry out of bounds: a")) { try parse([entry("a", .max - 1, 10)]) }
        #expect(throws: PackError.corrupted("entry out of bounds: a")) { try parse([entry("a", 0, 10)]) }
        #expect(throws: PackError.corrupted("the index is not sorted by path")) { try parse([entry("b", 64, 1), entry("a", 80, 1)]) }
        #expect(throws: PackError.corrupted("the index is not sorted by path")) { try parse([entry("a", 64, 1), entry("a", 80, 1)]) }
        #expect(throws: PackError.invalidPath("../a")) { try parse([entry("../a", 64, 1)]) }
        #expect(throws: PackError.corrupted("the number of index entries is invalid")) { try parse([entry("a", 64, 1)], count: .max) }
        #expect(throws: PackError.corrupted("there is extra data after the index")) { try parse([entry("a", 64, 1), entry("b", 80, 1)], count: 1) }
    }

    @Test func newerMinorVersionStillOpens() throws {
        var header = PackHeader(indexOffset: 64, indexLength: 0, fileLength: 64, indexCRC: 0, entryCount: 0, tailOffset: 64)
        header.minor = 9
        #expect(try PackHeader(parsing: header.encoded()).minor == 9)
    }
}
