import Foundation
import Testing
@testable import IELTSCore

struct RecordTests {
    private let folder = URL.temporaryDirectory.appending(path: "RecordTests-\(UUID().uuidString)", directoryHint: .isDirectory)
    private var path: String { folder.appending(path: "Records.sqlite").path }
    /// When the earlier version was used for the last time.
    private let day = Date(timeIntervalSince1970: 1_700_000_000.125)

    private func essay(_ text: String, pack: String = "pack", elapsed: Double = 1) -> Essay {
        Essay(id: UUID(), packId: pack, unitId: "w1", text: text, startedAt: .now, updatedAt: .now, submittedAt: .now, elapsed: elapsed, isMock: false)
    }

    private func essays(_ essays: Essay...) -> ImportedRecords { ImportedRecords(attempts: [], mistakes: [], annotations: [], essays: essays, spelling: []) }

    @Test func earlierRecordsAreTakenOverOnce() async throws {
        defer { try? FileManager.default.removeItem(at: folder) }
        let database = try RecordDatabase(path: path)
        let store = RecordStore(database: database, packID: "pack"), other = RecordStore(database: database, packID: "other")
        let list = Watcher { store.essays }, attempts = Watcher { store.attempts }
        #expect(!database.hasImported(changedAt: day) && list.value.isEmpty)
        let records = essays(essay("One"), essay("Two", pack: "other"))
        #expect(database.importRecords(records, changedAt: day))
        await settle()
        #expect(list.value.map(\.text) == ["One"] && other.essays.map(\.text) == ["Two"])
        #expect(database.hasImported(changedAt: day))
        #expect(attempts.value.isEmpty)
        #expect(database.importRecords(records, changedAt: day) && store.essays.count == 1)

        // Somebody goes back to it for a while.
        #expect(!database.hasImported(changedAt: .now))
        #expect(database.importRecords(essays(records.essays[0], essay("Three")), changedAt: .now) && store.essays.count == 2)
        database.close()
    }

    @Test func aFailureIsReported() async throws {
        defer { try? FileManager.default.removeItem(at: folder) }
        let database = try RecordDatabase(path: path)
        let store = RecordStore(database: database, packID: "pack")
        let failure = Watcher { database.failure }
        #expect(failure.value == nil)
        // The file has no place for a time that isn't a number.
        let broken = essays(essay("One"), essay("Two", elapsed: .nan))
        #expect(!database.importRecords(broken, changedAt: day))
        await settle()
        #expect(failure.value?.isEmpty == false && store.essays.isEmpty && !database.hasImported(changedAt: day))

        // The user closes the message, and the same failure is a new one.
        database.failure = nil
        #expect(!database.importRecords(broken, changedAt: day))
        #expect(database.failure != nil)
        #expect(database.importRecords(essays(essay("One")), changedAt: day) && store.essays.count == 1)
        database.close()
    }

    /// Reading a list while a view is drawn must not change what the view depends on.
    @Test func aFailedReadIsReportedAfterwards() async throws {
        defer { try? FileManager.default.removeItem(at: folder) }
        let healthy = try RecordDatabase(path: path)
        #expect(healthy.importRecords(essays(essay("One")), changedAt: day))
        healthy.close()
        // Only the start of the file, with the names of the tables, stays readable.
        var file = try Data(contentsOf: URL(filePath: path))
        file.replaceSubrange(8192..., with: Data(repeating: 7, count: file.count - 8192))
        try file.write(to: URL(filePath: path))

        let database = try RecordDatabase(path: path)
        let store = RecordStore(database: database, packID: "pack")
        #expect(store.essays.isEmpty && database.failure == nil)
        await settle()
        #expect(database.failure?.isEmpty == false)
        database.close()
    }

    @Test func aFolderIsNoDatabase() throws {
        defer { try? FileManager.default.removeItem(at: folder) }
        try FileManager.default.createDirectory(at: folder.appending(path: "Records.sqlite"), withIntermediateDirectories: true)
        do {
            _ = try RecordDatabase(path: path)
            Issue.record("a folder was opened")
        } catch {
            #expect(error is RecordError && !error.localizedDescription.isEmpty)
        }
    }
}
