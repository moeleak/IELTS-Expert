import Foundation
import Observation

/// The file with the records of all question packs.
///
/// Its revisions tell the lists of `RecordStore` when to read their records again.
@Observable
public final class RecordDatabase: Synced {
    @ObservationIgnored public let core: CoreRecordDatabase
    @ObservationIgnored let group = SyncGroup()

    private(set) var attempts: UInt64 = 0
    private(set) var mistakes: UInt64 = 0
    private(set) var annotations: UInt64 = 0
    private(set) var essays: UInt64 = 0
    private(set) var spelling: UInt64 = 0
    /// Why records could not be saved or read, in the language of the interface. Set it to nil once the user has seen it.
    public var failure: String?
    @ObservationIgnored private var failures: UInt64 = 0

    /// Opens a file, or creates it together with its folder.
    public init(path: String) throws {
        core = try CoreRecordDatabase(path: path)
        group.add(self)
    }

    /// Whether everything in the file of the earlier versions was already taken over. `changedAt` is when that file was last changed.
    public func hasImported(changedAt: Date) -> Bool { core.hasImported(changedAt: changedAt) }

    /// Takes over the records of earlier versions, all or none of them. Nothing happens the second time, unless the file was changed since then: that adds what is newer.
    ///
    /// Returns false when they can't be saved; the reason is in `failure`.
    public func importRecords(_ records: ImportedRecords, changedAt: Date) -> Bool { group.change { core.importRecords(records: records, changedAt: changedAt) } }

    /// Closes the file at the end of the app.
    public func close() { group.change { core.close() } }

    /// Views read records while they are drawn and mustn't change anything then, so a failure is shown afterwards.
    func lookForFailures() {
        if core.revisions().failures != failures { Task { sync() } }
    }

    func sync() {
        let revisions = core.revisions()
        update(\.attempts, to: revisions.attempts)
        update(\.mistakes, to: revisions.mistakes)
        update(\.annotations, to: revisions.annotations)
        update(\.essays, to: revisions.essays)
        update(\.spelling, to: revisions.spelling)
        if failures != revisions.failures {
            failures = revisions.failures
            update(\.failure, to: core.lastFailure())
        }
    }
}
