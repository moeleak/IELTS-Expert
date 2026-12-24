import Foundation
import Testing
@testable import IELTSCore

/// The question pack, its downloads and the lists.
struct LibraryTests {
    private let folder = URL.temporaryDirectory.appending(path: "LibraryTests-\(UUID().uuidString)", directoryHint: .isDirectory)
    private let preferences = MemoryPreferences()

    private func makeLibrary(_ address: String? = nil) -> LibraryModel {
        LibraryModel(
            configuration: AppConfiguration(version: "1.0.0", folder: folder.path, testPackAddress: address), fetcher: HttpFetcher(appVersion: "1.0.0", proxies: nil),
            preferences: preferences, disk: LargeDisk())
    }

    private func cleanUp() { try? FileManager.default.removeItem(at: folder) }

    @Test func theUserChoosesAFile() async throws {
        defer { cleanUp() }
        let library = makeLibrary()
        let phase = Watcher { library.phase }, alert = Watcher { library.alert }
        #expect(phase.value == .opening && library.canChoosePack && !library.hasOnlinePack)
        await library.open()
        await settle()
        #expect(phase.value == .choosing && library.content == nil)

        await library.openCustomPack(URL(filePath: "/missing.ieltspack"))
        await settle()
        #expect(alert.value?.contains("missing.ieltspack") == true && phase.value == .choosing)
        library.alert = nil

        await library.openCustomPack(URL(filePath: Fixture.samplePack))
        await settle()
        let content = try #require(library.content)
        #expect(phase.value == .ready(content) && library.alert == nil)
        #expect(library.customPack?.path == Fixture.samplePack && preferences.customPack() == Fixture.samplePack && !library.usesOnlinePack)

        // The same content is the same object, so that open exercises and lists stay.
        let changes = phase.changes
        try await library.prepare(content.paths(forExam: "sample-l1"))
        await settle()
        #expect(library.content === content && phase.changes == changes)
        library.close()
        #expect(library.content == nil)
    }

    @Test func listsAreFilteredAndSorted() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let list = fixture.library.rows(of: .reading, in: fixture.content, store: fixture.store)
        #expect(list.rows.map(\.id) == fixture.units(.reading).map(\.id))
        #expect(fixture.library.rows(of: .reading, in: fixture.content, store: fixture.store) === list)
        #expect(list.choices.parts.map(\.part) == [1, 2, 3])
        let backwards = list.rows(filter: LibraryFilter(query: "", album: nil, part: nil, kind: nil, status: nil), order: LibraryOrder(column: .part, isDescending: true))
        #expect(backwards.map(\.part) == [3, 2, 1])
        let second = list.rows(filter: LibraryFilter(query: "", album: nil, part: 2, kind: nil, status: nil), order: LibraryOrder(column: .part, isDescending: false))
        #expect(second.map(\.id) == ["sample-r2"])
    }

    // MARK: Online

    private func makeServer() async throws -> TestServer {
        let manifest = try await LibraryContent(contentsOf: URL(filePath: Fixture.samplePack)).manifest
        return try TestServer(pack: Data(contentsOf: URL(filePath: Fixture.samplePack)), manifest: manifest)
    }

    @Test func theOnlinePackIsDownloaded() async throws {
        defer { cleanUp() }
        let server = try await makeServer()
        defer { server.stop() }
        let library = makeLibrary(server.address)
        await library.open()
        #expect(library.phase == .choosing && library.hasOnlinePack)
        await library.openOnlinePack()
        let content = try #require(library.content)
        #expect(library.usesOnlinePack && library.isStreaming && library.missingBytes > 0 && preferences.usesOnlinePack())

        let database = try RecordDatabase(path: folder.appending(path: "Records.sqlite").path)
        let store = RecordStore(database: database, packID: content.packID)
        let isDownloaded = Watcher { library.rows(of: .listening, in: content, store: store).rows.first { $0.id == "sample-l1" }?.isDownloaded }
        #expect(isDownloaded.value == false)
        var progress: [DownloadProgress] = []
        try await library.prepare(content.paths(forExam: "sample-l1")) { progress.append($0) }
        await settle()
        #expect(isDownloaded.value == true)
        #expect(progress.last.map { $0.received == $0.total } == true)

        // The rest arrives in the background, so only the observer tells about it.
        let download = Watcher { library.fullDownload }
        library.startFullDownload()
        try await wait { !library.isStreaming && library.fullDownload == .idle }
        #expect(library.missingBytes == 0 && download.changes > 0)
        library.close()
        database.close()
    }

    @Test func cancellingATaskCancelsTheCall() async throws {
        defer { cleanUp() }
        let server = try await makeServer()
        defer { server.stop() }
        let library = makeLibrary(server.address)
        await library.openOnlinePack()
        let content = try #require(library.content)

        server.isWaiting = true
        let task = Task { try await library.prepare(content.paths(forExam: "sample-l1")) }
        let sound = Task { try await content.data(at: content.exams["sample-l2"]!.media[0]) }
        try await Task.sleep(for: .milliseconds(200))
        let start = ContinuousClock.now
        task.cancel()
        sound.cancel()
        await #expect(throws: CancellationError.self) { try await task.value }
        await #expect(throws: CancellationError.self) { _ = try await sound.value }
        #expect(ContinuousClock.now - start < .seconds(10), "the calls waited for the server")

        // The downloads go on when they are asked for again.
        server.isWaiting = false
        try await library.prepare(content.paths(forExam: "sample-l1"))
        library.close()
    }

    @Test func updatesAreFound() async throws {
        defer { cleanUp() }
        let server = try await makeServer()
        defer { server.stop() }
        let configuration = AppConfiguration(
            version: "1.0.0", folder: folder.path, repository: "owner/app", testPackAddress: server.address, testReleaseAddress: server.address + "/release.json")
        let fetcher = HttpFetcher(appVersion: "1.0.0", proxies: nil)
        let library = LibraryModel(configuration: configuration, fetcher: fetcher, preferences: preferences, disk: LargeDisk())
        await library.openOnlinePack()
        let updates = UpdateModel(configuration: configuration, library: library, fetcher: fetcher, preferences: preferences)
        let isChecking = Watcher { updates.isChecking }, app = Watcher { updates.appUpdate }
        // Only the observer tells about a check in the background.
        updates.startAutomaticChecks()
        try await wait { app.value?.version == "9.0.0" }
        #expect(app.value?.notes == "What is new" && updates.packUpdate == nil)
        updates.stopAutomaticChecks()
        updates.skip(try #require(updates.appUpdate))
        await settle()
        #expect(app.value == nil && preferences.skippedVersion() == "9.0.0")

        #expect(await updates.check() == .found)
        await settle()
        #expect(app.value?.version == "9.0.0" && !isChecking.value)
        updates.packInstalled()
        #expect(updates.packUpdate == nil)
        library.close()
    }
}
