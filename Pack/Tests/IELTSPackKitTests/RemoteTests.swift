import Foundation
import Testing
@testable import IELTSPackKit
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

/// Starts Tests/Support/range_server.py and tests over real HTTP connections.
final class RangeServer {
    let base: URL
    private let process = Process()

    init(directory: URL) throws {
        let script = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("Support/range_server.py")
        let output = Pipe()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/env")
        process.arguments = ["python3", script.path, directory.path]
        process.standardOutput = output
        try process.run()
        var line = Data()
        while let byte = try output.fileHandleForReading.read(upToCount: 1), !byte.isEmpty, byte != Data("\n".utf8) { line += byte }
        let port = try #require(String(decoding: line, as: UTF8.self).split(separator: " ").last.flatMap { Int($0) })
        base = try #require(URL(string: "http://127.0.0.1:\(port)/"))
    }

    deinit { process.terminate() }

    func fail(_ mode: String, count: Int = 1_000_000) async throws {
        _ = try await HTTPFetcher().fetch(try #require(URL(string: "__fault?mode=\(mode)&count=\(count)", relativeTo: base)), limit: 100)
    }

    /// The file requests received since the last call.
    func requests() async throws -> [String] {
        let data = try await HTTPFetcher().fetch(base.appendingPathComponent("__log"), limit: 1 << 20)
        return try #require(try JSONSerialization.jsonObject(with: data) as? [[Any]]).map { "\($0[0]) \($0[1])" }
    }
}

@Suite struct RemoteTests {
    private static let media = (0..<12).map { ("media/\(String(format: "%02d", $0)).mp3", Sample.media($0, count: 1000 + $0 * 7)) }

    /// Directories: bucket/ stands in for the bucket, cache/ is the local cache.
    private final class Fixture {
        let directory: TemporaryDirectory
        let server: RangeServer
        var bucket: URL { directory.url.appendingPathComponent("bucket") }
        var cache: URL { directory.url.appendingPathComponent("cache") }
        var library: PackLibrary { PackLibrary(base: server.base, directory: cache, appVersion: "1.0.0") }

        init() throws {
            directory = try TemporaryDirectory()
            let bucket = directory.url.appendingPathComponent("bucket")
            try FileManager.default.createDirectory(at: bucket, withIntermediateDirectories: true)
            server = try RangeServer(directory: bucket)
        }

        func publish(_ version: String, media: [(String, Data)] = RemoteTests.media, minimumApp: String = "1.0") throws {
            let file = "pack-\(version).ieltspack"
            let header = try Sample.write(to: bucket.appendingPathComponent(file), version: version, media: media)
            let release = PackRelease(packID: Sample.packID, version: version, file: file, size: header.fileLength, minimumAppVersion: minimumApp)
            try JSONEncoder().encode(release).write(to: bucket.appendingPathComponent(PackRelease.fileName))
        }

        func open(_ version: String = "1") async throws -> RemotePackSource {
            try await RemotePackSource.open(url: server.base.appendingPathComponent("pack-\(version).ieltspack"), directory: cache, fetcher: HTTPFetcher(), retryDelay: .milliseconds(5))
        }
    }

    @Test func opensWithTwoRequestsAndCachesEntries() async throws {
        let f = try Fixture()
        try f.publish("1")
        let source = try await f.open()
        let reader = try await PackReader(source: source)
        _ = try await reader.catalog()
        #expect(try await f.server.requests().count == 2) // Header and tail
        #expect(await source.isAvailable([PackPath.catalog]))
        #expect(await !source.isAvailable(["media/03.mp3"]))

        #expect(try await reader.data(at: "media/03.mp3") == Self.media[3].1)
        #expect(try await reader.data(at: "media/03.mp3") == Self.media[3].1)
        #expect(try await f.server.requests().count == 1)

        // Reopened offline: cached content works, the rest reports a network error.
        try await f.server.fail("status-503")
        let again = try await PackReader(source: try await f.open())
        #expect(try await again.data(at: "media/03.mp3") == Self.media[3].1)
        await #expect(throws: PackError.http(status: 503)) { try await again.data(at: "media/04.mp3") }
    }

    @Test func prepareReportsProgressAndMergesNeighbours() async throws {
        let f = try Fixture()
        try f.publish("1")
        let source = try await f.open()
        _ = try await f.server.requests()
        let seen = Recorder()
        try await source.prepare(["media/02.mp3", "media/01.mp3", "media/09.mp3"]) { seen.add($0) }
        #expect(try await f.server.requests().count == 2)
        #expect(seen.values.first?.received == 0)
        #expect(seen.values.map(\.received).max() == seen.values.last?.total)
        #expect(await source.isAvailable(["media/01.mp3", "media/02.mp3", "media/09.mp3"]))
        #expect(await source.available(among: ["x": ["media/01.mp3", "media/09.mp3"], "y": ["media/01.mp3", "media/03.mp3"], "z": ["missing"]]) == ["x"])
    }

    @Test func fullDownloadEqualsOriginal() async throws {
        let f = try Fixture()
        try f.publish("1")
        let source = try await f.open()
        _ = try await source.load(try #require(try await PackReader(source: source).index["media/05.mp3"]))
        try await source.downloadAll()
        #expect(await source.missingBytes == 0)
        #expect(try FileManager.default.contentsOfDirectory(atPath: f.cache.path) == ["pack-1.ieltspack"])
        #expect(try Data(contentsOf: f.cache.appendingPathComponent("pack-1.ieltspack")) == Data(contentsOf: f.bucket.appendingPathComponent("pack-1.ieltspack")))
    }

    @Test func resumesAfterInterruption() async throws {
        let f = try Fixture()
        // Every entry is larger than half the merge limit, so each needs its own request.
        let large = (0..<4).map { ("media/\($0).mp3", Sample.media($0, count: 5 << 20)) }
        try f.publish("1", media: large)
        var source: RemotePackSource? = try await f.open()
        try await source!.prepare(["media/0.mp3", "media/2.mp3"])
        try await f.server.fail("truncate")
        await #expect(throws: PackError.self) { try await source!.downloadAll() }
        source = nil
        try await f.server.fail("none")
        _ = try await f.server.requests()
        try await f.open().downloadAll()
        #expect(try await f.server.requests().count == 2) // Only fetches 1 and 3; reopening doesn't request the header again
        #expect(try Data(contentsOf: f.cache.appendingPathComponent("pack-1.ieltspack")) == Data(contentsOf: f.bucket.appendingPathComponent("pack-1.ieltspack")))
    }

    @Test func cancellationStopsAndKeepsProgress() async throws {
        let f = try Fixture()
        try f.publish("1", media: (0..<8).map { ("media/\($0).mp3", Sample.media($0, count: 5 << 20)) })
        let source = try await f.open()
        let task = Task { try await source.downloadAll() }
        while await source.missingBytes == 40 << 20 { try await Task.sleep(for: .milliseconds(1)) }
        task.cancel()
        await #expect(throws: CancellationError.self) { try await task.value }
        try await source.downloadAll()
        #expect(await source.missingBytes == 0)
    }

    @Test func transientFaultsAreRetried() async throws {
        let f = try Fixture()
        try f.publish("1")
        let source = try await f.open()
        let reader = try await PackReader(source: source)
        for mode in ["status-503", "truncate", "corrupt"] {
            try await f.server.fail(mode, count: 2)
            let path = "media/0\(["status-503", "truncate", "corrupt"].firstIndex(of: mode)!).mp3"
            _ = try await reader.data(at: path)
        }
        try await f.server.fail("corrupt")
        await #expect(throws: PackError.checksumMismatch(path: "media/08.mp3")) { try await reader.data(at: "media/08.mp3") }
        #expect(await !source.isAvailable(["media/08.mp3"]))
    }

    @Test func permanentFaultsFailFast() async throws {
        let f = try Fixture()
        try f.publish("1", media: [("media/big.mp3", Sample.media(1, count: 30 << 20))])
        let source = try await f.open()
        let entry = try #require(try await PackReader(source: source).index["media/big.mp3"])
        _ = try await f.server.requests()
        for (mode, error) in [("ignore-range", PackError.rangeNotSupported), ("wrong-total", .remoteChanged), ("status-404", .http(status: 404))] {
            try await f.server.fail(mode)
            await #expect(throws: error) { try await source.load(entry) }
            #expect(try await f.server.requests().count == 1)
        }
    }

    @Test func damagedCacheIsDownloadedAgain() async throws {
        let f = try Fixture()
        try f.publish("1")
        let entry: PackEntry
        do {
            let source = try await f.open()
            entry = try #require(try await PackReader(source: source).index["media/02.mp3"])
            _ = try await source.load(entry)
        }
        let partial = f.cache.appendingPathComponent("pack-1.ieltspack.partial")
        let handle = try FileHandle(forWritingTo: partial)
        try handle.seek(toOffset: entry.offset)
        try handle.write(contentsOf: Data(count: 100))
        try handle.close()
        #expect(try await f.open().load(entry) == Self.media[2].1)

        try Data("junk".utf8).write(to: partial)
        #expect(try await f.open().load(entry) == Self.media[2].1)
    }

    // MARK: Pack management

    @Test func firstOpenThenOffline() async throws {
        let f = try Fixture()
        try f.publish("1")
        #expect(try await f.library.open().manifest.contentVersion == "1")
        try await f.server.fail("status-503")
        #expect(try await f.library.open().manifest.contentVersion == "1")
        #expect(await f.library.activeRelease()?.version == "1")
    }

    @Test func updateReusesUnchangedEntries() async throws {
        let f = try Fixture()
        try f.publish("1")
        let library = f.library
        let old = try await library.open()
        try await #require(old.source as? RemotePackSource).prepare(["media/00.mp3", "media/01.mp3", "media/02.mp3"])

        var changed = Self.media
        changed[1].1 = Sample.media(99, count: 1500)
        changed.insert(("media/00a.mp3", Sample.media(50, count: 10)), at: 1)
        try f.publish("2", media: changed)
        let release = try await library.latestRelease()
        #expect(release.isNewer(than: "1"))
        let new = try await library.install(release)
        let source = try #require(new.source as? RemotePackSource)
        #expect(await source.isAvailable(["media/00.mp3", "media/02.mp3"]))
        #expect(await !source.isAvailable(["media/01.mp3"]))
        #expect(try await new.data(at: "media/01.mp3") == Sample.media(99, count: 1500))
        #expect(try FileManager.default.contentsOfDirectory(atPath: f.cache.path).sorted() == ["active.json", "pack-2.ieltspack.have", "pack-2.ieltspack.partial"])
        // An old version that is still open stays readable after the switch.
        #expect(try await old.data(at: "media/02.mp3") == Self.media[2].1)
    }

    @Test func updateFromCompletePackNeedsNoMediaDownload() async throws {
        let f = try Fixture()
        try f.publish("1")
        let library = f.library
        try await #require(try await library.open().source as? RemotePackSource).downloadAll()
        #expect(try await library.open().source is FilePackSource)
        try f.publish("2")
        let release = try await library.latestRelease()
        _ = try await f.server.requests()
        _ = try await library.install(release)
        #expect(try await f.server.requests().count == 2)
        #expect(try await library.open().source is FilePackSource)
        #expect(try await library.open().manifest.contentVersion == "2")
    }

    @Test func failedUpdateKeepsOldVersion() async throws {
        let f = try Fixture()
        try f.publish("1")
        let library = f.library
        _ = try await library.open()
        try f.publish("2")
        try FileManager.default.removeItem(at: f.bucket.appendingPathComponent("pack-2.ieltspack"))
        await #expect(throws: PackError.http(status: 404)) { try await library.install(try await library.latestRelease()) }
        #expect(try await library.open().manifest.contentVersion == "1")

        try f.publish("3", minimumApp: "1.5")
        await #expect(throws: PackError.appUpdateRequired(version: "1.5")) { try await library.install(try await library.latestRelease()) }
        #expect(await library.activeRelease()?.version == "1")
    }

    @Test func badManifestAndClear() async throws {
        let f = try Fixture()
        try f.publish("1")
        let library = f.library
        _ = try await library.open()
        await library.clear()
        #expect(try FileManager.default.contentsOfDirectory(atPath: f.cache.path).isEmpty)
        try Data("<html>".utf8).write(to: f.bucket.appendingPathComponent(PackRelease.fileName))
        await #expect(throws: PackError.corrupted("can’t parse latest.json")) { try await library.open() }
        try Data(count: 100 << 10).write(to: f.bucket.appendingPathComponent(PackRelease.fileName))
        await #expect(throws: PackError.corrupted("the server returned too much data")) { try await library.latestRelease() }
    }
}

private final class Recorder: @unchecked Sendable {
    private let lock = NSLock()
    private var items: [DownloadProgress] = []
    func add(_ value: DownloadProgress) { lock.withLock { items.append(value) } }
    var values: [DownloadProgress] { lock.withLock { items } }
}
