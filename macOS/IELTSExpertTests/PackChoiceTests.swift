import Foundation
import IELTSPackKit
import Testing
@testable import IELTSExpert

/// Which question pack each edition opens, and what the user can change.
@MainActor @Suite struct PackChoiceTests {
    private struct Offline: HTTPFetching {
        func fetch(_ url: URL, limit: Int) async throws -> Data { throw URLError(.notConnectedToInternet) }
        func fetch(_ url: URL, range: Range<UInt64>, total: UInt64?, progress: @escaping @Sendable (Int) -> Void) async throws -> Data { throw URLError(.notConnectedToInternet) }
    }

    private let directory = URL.temporaryDirectory.appending(path: "PackChoiceTests-\(UUID().uuidString)", directoryHint: .isDirectory)
    private let suite = "PackChoiceTests-\(UUID().uuidString)"
    private var defaults: UserDefaults { UserDefaults(suiteName: suite)! }
    private var online: PackLibrary { PackLibrary(base: URL(string: "https://bucket.example.com")!, directory: directory.appending(path: "Packs"), appVersion: "1.0.0", fetcher: Offline()) }

    private func makePack(_ name: String) throws -> URL {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let url = directory.appending(path: name)
        let writer = try PackWriter(destination: url)
        writer.beginTail()
        let catalog = Catalog(albums: [], exams: [], writing: [], spelling: [], recall: [], introAudio: nil, outroAudio: nil)
        try writer.add(JSONEncoder().encode(catalog), path: PackPath.catalog, kind: .json)
        try writer.add(JSONEncoder().encode(PackManifest(packID: name, contentVersion: "1", title: name, createdAt: "2026-12-22", counts: .init())), path: PackPath.manifest, kind: .json)
        _ = try writer.finish()
        return url
    }

    @Test func offlineEditionAlwaysUsesItsOwnPack() async throws {
        defer { cleanUp() }
        let bundled = try makePack("bundled.ieltspack"), other = try makePack("other.ieltspack")
        // Chosen earlier in the standard edition, which shares the settings.
        await LibraryModel(bundled: nil, online: nil, defaults: defaults).openCustomPack(other)

        let library = LibraryModel(bundled: bundled, online: online, defaults: defaults)
        #expect(!library.canChoosePack && library.online == nil && library.customPack == nil)
        await library.open()
        #expect(library.content?.packID == "bundled.ieltspack")
        await library.openCustomPack(other)
        #expect(library.content?.packID == "bundled.ieltspack")
        #expect(library.alert != nil)
        await library.openOnlinePack()
        #expect(library.content?.packID == "bundled.ieltspack")
    }

    @Test func standardEditionAsksFirstAndRemembersTheFile() async throws {
        defer { cleanUp() }
        let file = try makePack("mine.ieltspack")
        let library = LibraryModel(bundled: nil, online: online, defaults: defaults)
        await library.open()
        guard case .choosing = library.phase else { return #expect(Bool(false), "nothing is chosen yet, but the phase is \(library.phase)") }

        await library.openCustomPack(file)
        #expect(library.content?.packID == "mine.ieltspack")
        #expect(library.onlinePackVersion == nil)

        let relaunched = LibraryModel(bundled: nil, online: online, defaults: defaults)
        await relaunched.open()
        #expect(relaunched.content?.packID == "mine.ieltspack")
    }

    @Test func missingFileIsReportedInsteadOfUsingAnotherPack() async throws {
        defer { cleanUp() }
        let file = try makePack("mine.ieltspack")
        let library = LibraryModel(bundled: nil, online: online, defaults: defaults)
        await library.openCustomPack(file)
        try FileManager.default.removeItem(at: file)
        await library.open()
        guard case .failed(let message) = library.phase else { return #expect(Bool(false), "the file is gone, but the phase is \(library.phase)") }
        #expect(message.contains("mine.ieltspack"))
    }

    @Test func choosingTheOnlinePackIsRememberedAndCanBeChanged() async throws {
        defer { cleanUp() }
        let file = try makePack("mine.ieltspack")
        let library = LibraryModel(bundled: nil, online: online, defaults: defaults)
        await library.openCustomPack(file)
        await library.openOnlinePack()
        // There is no network, but the choice stays, so that trying again uses the online pack.
        guard case .failed = library.phase else { return #expect(Bool(false), "the phase is \(library.phase)") }
        #expect(library.usesOnlinePack && library.customPack == nil)
        #expect(LibraryModel(bundled: nil, online: online, defaults: defaults).usesOnlinePack)

        await library.openCustomPack(file)
        #expect(!library.usesOnlinePack)
        #expect(library.content?.packID == "mine.ieltspack")
        #expect(!LibraryModel(bundled: nil, online: online, defaults: defaults).usesOnlinePack)
    }

    @Test func withoutBucketOnlyFilesCanBeOpened() async {
        defer { cleanUp() }
        let library = LibraryModel(bundled: nil, online: nil, defaults: defaults)
        await library.openOnlinePack()
        await library.open()
        guard case .choosing = library.phase else { return #expect(Bool(false), "the phase is \(library.phase)") }
    }

    private func cleanUp() {
        try? FileManager.default.removeItem(at: directory)
        UserDefaults.standard.removePersistentDomain(forName: suite)
    }
}
