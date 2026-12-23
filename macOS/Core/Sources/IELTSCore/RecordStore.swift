import Foundation
import Observation

/// The records of one question pack. The lists are read when a view needs them, and again after records of their kind have changed.
@Observable
public final class RecordStore {
    @ObservationIgnored public let core: CoreRecordStore
    @ObservationIgnored public let packID: String
    @ObservationIgnored let database: RecordDatabase

    @ObservationIgnored private var attemptList = Cache<UInt64, [Attempt]>()
    @ObservationIgnored private var essayList = Cache<UInt64, [Essay]>()
    @ObservationIgnored private var mistakeList = Cache<UInt64, [Mistake]>()
    @ObservationIgnored private var mistakeCount = Cache<UInt64, Int>()
    @ObservationIgnored private var spellingList = Cache<UInt64, [SpellingRecord]>()
    @ObservationIgnored private var annotationLists = Cache<UInt64, [String: [Annotation]]>()
    @ObservationIgnored private var historyList = Cache<HistoryKey, [HistoryRow]>()
    @ObservationIgnored private var mistakeGroupList = Cache<MistakeKey, [MistakeGroup]>()

    private struct HistoryKey: Equatable {
        let content: LibraryContent
        let attempts, essays: UInt64
    }

    private struct MistakeKey: Equatable {
        let content: LibraryContent
        let subject: Subject?
        let includesMastered: Bool
        let mistakes: UInt64
    }

    public init(database: RecordDatabase, packID: String) {
        self.database = database
        self.packID = packID
        core = CoreRecordStore(database: database.core, packId: packID)
    }

    // MARK: Lists

    /// The latest first.
    public var attempts: [Attempt] { read(&attemptList, database.attempts) { core.attempts() } }
    /// The latest first.
    public var essays: [Essay] { read(&essayList, database.essays) { core.essays() } }
    /// The latest first.
    public var mistakes: [Mistake] { read(&mistakeList, database.mistakes) { core.mistakes() } }
    public var openMistakeCount: Int { read(&mistakeCount, database.mistakes) { core.openMistakeCount() } }
    public var spelling: [SpellingRecord] { read(&spellingList, database.spelling) { core.spelling() } }

    public func attempt(_ id: UUID) -> Attempt? {
        _ = database.attempts
        return core.attempt(id: id)
    }

    public func essay(_ id: UUID) -> Essay? {
        _ = database.essays
        return core.essay(id: id)
    }

    /// The highlights and notes of a unit.
    public func annotations(unitID: String) -> [Annotation] {
        var lists = read(&annotationLists, database.annotations) { [:] }
        if let list = lists[unitID] { return list }
        let list = core.annotations(unitId: unitID)
        lists[unitID] = list
        annotationLists.value = lists
        database.lookForFailures()
        return list
    }

    /// Attempts and essays together, the latest first.
    public func history(in content: LibraryContent) -> [HistoryRow] {
        read(&historyList, HistoryKey(content: content, attempts: database.attempts, essays: database.essays)) { historyRows(content: content.core, store: core) }
    }

    /// The mistakes by unit, the unit with the latest one first.
    public func mistakeGroups(in content: LibraryContent, subject: Subject?, includesMastered: Bool) -> [MistakeGroup] {
        let key = MistakeKey(content: content, subject: subject, includesMastered: includesMastered, mistakes: database.mistakes)
        return read(&mistakeGroupList, key) { IELTSCoreBindings.mistakeGroups(content: content.core, store: core, subject: subject, includesMastered: includesMastered) }
    }

    private func read<Key: Equatable, Value>(_ cache: inout Cache<Key, Value>, _ key: Key, _ records: () -> Value) -> Value {
        if let value = cache.value, cache.key == key { return value }
        let value = records()
        cache = Cache(key: key, value: value)
        database.lookForFailures()
        return value
    }

    // MARK: Changes

    /// Adds a highlight, or a note when there is a text for it. Highlights that overlap become one.
    ///
    /// Returns the identifier, or nil when it can't be saved.
    @discardableResult
    public func annotate(unitID: String, anchor: String, range: TextSpan, in text: String, note: String?) -> Int64? {
        database.group.change { core.annotate(unitId: unitID, anchor: anchor, range: range, text: text, note: note) }
    }

    /// Without a note the annotation stays as a highlight.
    public func updateNote(_ id: Int64, to note: String?) { database.group.change { _ = core.updateNote(annotationId: id, note: note) } }
    public func deleteAnnotation(_ id: Int64) { database.group.change { _ = core.deleteAnnotation(id: id) } }
    public func deleteAttempt(_ id: UUID) { database.group.change { _ = core.deleteAttempt(id: id) } }
    public func deleteEssay(_ id: UUID) { database.group.change { _ = core.deleteEssays(ids: [id]) } }
    public func setMastered(_ mistake: Mistake, _ isMastered: Bool) { database.group.change { _ = core.setMastered(mistakeId: mistake.id, isMastered: isMastered) } }
}

/// What was read for a key, until it is read for another one.
struct Cache<Key: Equatable, Value> {
    var key: Key?
    var value: Value?
}
