import Foundation
import Observation
import Synchronization
import Testing
@testable import IELTSCore

/// The library as the app uses it, with the pack of "make sample" and records in a folder of its own.
final class Fixture {
    static let samplePack = URL(filePath: #filePath).deletingLastPathComponent().appending(path: "../../../../build/sample/sample.ieltspack").standardizedFileURL.path

    let folder: URL
    let preferences = MemoryPreferences()
    let library: LibraryModel
    let database: RecordDatabase
    let sounds = SilentOutputs()
    let content: LibraryContent
    let store: RecordStore
    let practice: Practice

    init(pack: String = samplePack) async throws {
        folder = URL.temporaryDirectory.appending(path: "IELTSCoreTests-\(UUID().uuidString)", directoryHint: .isDirectory)
        library = LibraryModel(
            configuration: AppConfiguration(version: "1.0.0", folder: folder.path, bundledPack: pack), fetcher: HttpFetcher(appVersion: "1.0.0", proxies: nil),
            preferences: preferences, disk: LargeDisk())
        await library.open()
        content = try #require(library.content, "Run make sample first.")
        database = try RecordDatabase(path: folder.appending(path: "Records.sqlite").path)
        store = RecordStore(database: database, packID: content.packID)
        practice = Practice(content: content, store: store, outputs: sounds)
    }

    func close() {
        library.close()
        database.close()
        try? FileManager.default.removeItem(at: folder)
    }

    /// The units of the pack for a subject.
    func units(_ subject: Subject) -> [ExamSummary] { content.catalog.exams.filter { $0.subject == subject } }
}

nonisolated final class MemoryPreferences: Preferences {
    private struct Values {
        var customPack: String?
        var usesOnlinePack = false
        var skippedVersion: String?
    }
    private let values = Mutex(Values())

    func customPack() -> String? { values.withLock { $0.customPack } }
    func setCustomPack(path: String?) { values.withLock { $0.customPack = path } }
    func usesOnlinePack() -> Bool { values.withLock { $0.usesOnlinePack } }
    func setUsesOnlinePack(value: Bool) { values.withLock { $0.usesOnlinePack = value } }
    func checksForUpdates() -> Bool { true }
    func skippedVersion() -> String? { values.withLock { $0.skippedVersion } }
    func setSkippedVersion(version: String?) { values.withLock { $0.skippedVersion = version } }
}

nonisolated final class LargeDisk: DiskSpace {
    func available(folder: String) -> UInt64? { 1 << 40 }
}

/// Outputs without sound. The test moves them on by itself.
nonisolated final class SilentOutputs: AudioOutputs {
    private let created = Mutex<[Weak]>([])
    private struct Weak { weak let output: SilentOutput? }

    func makeOutput(for data: Data, format: AudioFormat, reports: AudioReports) throws -> any AudioOutput {
        let output = SilentOutput(duration: format.duration, reports: reports)
        created.withLock { $0.append(Weak(output: output)) }
        return output
    }

    /// Those that the library still holds.
    var outputs: [SilentOutput] { created.withLock { $0.compactMap(\.output) } }
    var openCount: Int { outputs.count { !$0.isClosed } }
}

nonisolated final class SilentOutput: AudioOutput {
    private struct State {
        var position = 0.0
        var isPlaying = false
        var isClosed = false
    }
    private let state = Mutex(State())
    private let length: Double
    let reports: AudioReports

    init(duration: Double, reports: AudioReports) {
        length = duration
        self.reports = reports
    }

    func duration() -> Double { length }
    func position() -> Double { state.withLock { $0.position } }
    func setPosition(seconds: Double) { state.withLock { $0.position = seconds } }
    func setRate(rate: Double) {}
    func play() { state.withLock { $0.isPlaying = true } }
    func pause() { state.withLock { $0.isPlaying = false } }
    func close() { state.withLock { $0.isClosed = true } }

    var isPlaying: Bool { state.withLock { $0.isPlaying } }
    var isClosed: Bool { state.withLock { $0.isClosed } }

    /// The sound plays on.
    func advance(by seconds: Double) { state.withLock { $0.position = min(length, $0.position + seconds) } }

    func finish() {
        state.withLock { $0.position = length }
        reports.ended()
    }
}

/// Counts how often a value is announced as changed, like a view that is drawn again each time.
final class Watcher<Value> {
    private(set) var changes = 0
    private(set) var value: Value
    private let read: () -> Value

    init(_ read: @escaping () -> Value) {
        self.read = read
        value = read()
        watch()
    }

    private func watch() {
        value = withObservationTracking(read) { [weak self] in
            // The property has its old value until the change is over.
            MainActor.assumeIsolated {
                self?.changes += 1
                Task { @MainActor in self?.watch() }
            }
        }
    }
}

/// Lets everything run that waits for the main actor.
func settle() async { for _ in 0..<20 { await Task.yield() } }

/// Waits until something is true that another thread or the clock changes.
func wait(_ comment: Comment? = nil, for condition: () -> Bool) async throws {
    for _ in 0..<1000 where !condition() { try await Task.sleep(for: .milliseconds(5)) }
    #expect(condition(), comment)
}
