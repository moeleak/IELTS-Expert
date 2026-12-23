import Foundation
import IELTSCore
import SwiftData
import Testing
@testable import IELTSExpert

/// Nobody may lose the records of the versions that kept them with SwiftData.
@MainActor @Suite final class EarlierRecordsTests {
    private let folder = URL.temporaryDirectory.appending(path: "EarlierRecordsTests-\(UUID().uuidString)", directoryHint: .isDirectory)
    private let suite = "EarlierRecordsTests-\(UUID().uuidString)"
    private let defaults: UserDefaults
    /// The new file keeps milliseconds.
    private let day = Date(timeIntervalSince1970: 1_700_000_000.125)

    init() throws {
        defaults = UserDefaults(suiteName: suite)!
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    }

    deinit {
        UserDefaults().removePersistentDomain(forName: suite)
        try? FileManager.default.removeItem(at: folder)
    }

    private var store: URL { folder.appending(path: "Records.store") }

    private func openDatabase() throws -> RecordDatabase { try RecordDatabase(path: folder.appending(path: "Records.sqlite").path) }

    /// Every field with a value, and once without those that may be missing.
    private var records: ImportedRecords {
        .init(
            attempts: [
                .init(
                    id: UUID(), packId: "pack", subject: .listening, isMock: true, title: "Listening Mock Exam", unitIds: ["l1", "l2"], startedAt: day, updatedAt: day + 60,
                    submittedAt: day + 120, elapsed: 61.5, responses: [1: "A", 12: "twelve “words”"], flagged: [2, 5], correct: 1, total: 40),
                .init(
                    id: UUID(), packId: "pack", subject: .reading, isMock: false, title: "Passage 1", unitIds: ["r1"], startedAt: day, updatedAt: day + 30, submittedAt: nil,
                    elapsed: 0, responses: [:], flagged: [3], correct: 0, total: 13),
                .init(
                    id: UUID(), packId: "other", subject: .reading, isMock: false, title: "Passage 2", unitIds: ["r1"], startedAt: day, updatedAt: day, submittedAt: day, elapsed: 5,
                    responses: [1: "TRUE"], flagged: [], correct: 1, total: 1),
            ],
            mistakes: [
                .init(packId: "pack", unitId: "l1", number: 3, subject: .listening, wrongCount: 2, lastWrongAt: day, masteredAt: day + 5, lastResponse: "B"),
                .init(packId: "pack", unitId: "r1", number: 3, subject: .reading, wrongCount: 1, lastWrongAt: day + 9, masteredAt: nil, lastResponse: ""),
            ],
            annotations: [
                .init(packId: "pack", unitId: "r1", anchor: "q:7", paragraph: -1, range: TextSpan(start: 4, length: 9), note: "Why?", quote: "the words", createdAt: day),
                .init(packId: "pack", unitId: "r1", anchor: nil, paragraph: 2, range: TextSpan(start: 0, length: 3), note: nil, quote: nil, createdAt: day + 1),
            ],
            essays: [
                .init(id: UUID(), packId: "pack", unitId: "w1", text: "First\nversion", startedAt: day, updatedAt: day + 2, submittedAt: day + 3, elapsed: 1200, isMock: true),
                .init(id: UUID(), packId: "pack", unitId: "w1", text: "Draft", startedAt: day + 4, updatedAt: day + 5, submittedAt: nil, elapsed: 7, isMock: false),
            ],
            spelling: [
                .init(packId: "pack", unitId: "s1", itemId: "s1-1", attempts: 3, mistakes: 2, isMastered: true, updatedAt: day),
                .init(packId: "pack", unitId: "s1", itemId: "s1-2", attempts: 1, mistakes: 1, isMastered: false, updatedAt: day),
            ])
    }

    private func save(_ records: ImportedRecords) throws {
        let container = try ModelContainer(
            for: EarlierRecords.Attempt.self, EarlierRecords.Mistake.self, EarlierRecords.Annotation.self, EarlierRecords.Essay.self, EarlierRecords.SpellingRecord.self,
            configurations: ModelConfiguration(url: store))
        let context = ModelContext(container)
        records.attempts.forEach { context.insert(EarlierRecords.Attempt($0)) }
        records.mistakes.forEach { context.insert(EarlierRecords.Mistake($0)) }
        records.annotations.forEach { context.insert(EarlierRecords.Annotation($0)) }
        records.essays.forEach { context.insert(EarlierRecords.Essay($0)) }
        records.spelling.forEach { context.insert(EarlierRecords.SpellingRecord($0)) }
        try context.save()
    }

    private func expect(_ records: ImportedRecords, in database: RecordDatabase) {
        for pack in Set(records.attempts.map(\.packId)) {
            let store = IELTSCore.RecordStore(database: database, packID: pack)
            #expect(store.attempts.sorted { $0.title < $1.title } == records.attempts.filter { $0.packId == pack }.sorted { $0.title < $1.title })
            #expect(store.essays.sorted { $0.text < $1.text } == records.essays.filter { $0.packId == pack }.sorted { $0.text < $1.text })

            let mistakes = store.mistakes.map {
                ImportedMistake(
                    packId: pack, unitId: $0.unitId, number: $0.number, subject: $0.subject, wrongCount: $0.wrongCount, lastWrongAt: $0.lastWrongAt, masteredAt: $0.masteredAt,
                    lastResponse: $0.lastResponse)
            }
            #expect(mistakes.sorted { $0.unitId < $1.unitId } == records.mistakes.filter { $0.packId == pack }.sorted { $0.unitId < $1.unitId })

            let annotations = Set(records.annotations.filter { $0.packId == pack }.map(\.unitId)).flatMap(store.annotations).sorted { $0.createdAt < $1.createdAt }
            let expected = records.annotations.filter { $0.packId == pack }.sorted { $0.createdAt < $1.createdAt }
            #expect(annotations.map(\.anchor) == expected.map { $0.anchor ?? paragraphAnchor(index: $0.paragraph) })
            #expect(annotations.map(\.range) == expected.map(\.range))
            #expect(annotations.map(\.note) == expected.map(\.note))
            #expect(annotations.map(\.quote) == expected.map { $0.quote ?? "" })
            #expect(annotations.map(\.createdAt) == expected.map(\.createdAt))

            let spelling = store.spelling.sorted { $0.itemId < $1.itemId }
            let words = records.spelling.filter { $0.packId == pack }.sorted { $0.itemId < $1.itemId }
            #expect(spelling == words.map { .init(unitId: $0.unitId, itemId: $0.itemId, attempts: $0.attempts, mistakes: $0.mistakes, isMastered: $0.isMastered) })
        }
    }

    private func contents() throws -> [String: Data] {
        let files = try FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil).filter { $0.lastPathComponent.hasPrefix("Records.store") }
        return try Dictionary(uniqueKeysWithValues: files.map { ($0.lastPathComponent, try Data(contentsOf: $0)) })
    }

    @Test func everythingIsTakenOverOnce() throws {
        let records = records
        try save(records)
        let before = try contents()

        let database = try openDatabase()
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) == nil)
        expect(records, in: database)
        #expect(try contents() == before)

        // What the user deletes from now on doesn't come back.
        IELTSCore.RecordStore(database: database, packID: "pack").deleteAttempt(records.attempts[0].id)
        database.close()
        let reopened = try openDatabase()
        #expect(EarlierRecords.takeOver(from: folder, into: reopened, defaults: defaults) == nil)
        #expect(IELTSCore.RecordStore(database: reopened, packID: "pack").attempts.count == 1)
        reopened.close()
    }

    /// The models of version 1.0, which may already be gone from the app when this test runs.
    @Test func theModelsOfTheLastVersionAreRead() throws {
        let container = try IELTSExpert.RecordStore.makeContainer(directory: folder)
        let attempt = IELTSExpert.Attempt(packID: "pack", subject: .listening, isMock: true, title: "Listening", unitIDs: ["l1", "l2"], total: 20)
        attempt.responses = [1: "A", 2: "two"]
        attempt.flagged = [2]
        attempt.submittedAt = .now
        let annotation = IELTSExpert.Annotation(packID: "pack", unitID: "r1", anchor: "q:7", range: NSRange(location: 4, length: 9), quote: "the words", note: "Why?")
        let essay = IELTSExpert.Essay(packID: "pack", unitID: "w1", text: "An essay")
        container.mainContext.insert(attempt)
        container.mainContext.insert(annotation)
        container.mainContext.insert(essay)
        container.mainContext.insert(IELTSExpert.Mistake(packID: "pack", unitID: "l1", number: 3, subject: .listening))
        container.mainContext.insert(IELTSExpert.SpellingRecord(packID: "pack", unitID: "s1", itemID: "s1-1"))
        try container.mainContext.save()

        let read = try EarlierRecords.read(store)
        let first = try #require(read.attempts.first)
        #expect(first.id == attempt.id && first.subject == .listening && first.unitIds == ["l1", "l2"] && first.responses == [1: "A", 2: "two"] && first.flagged == [2])
        #expect(first.startedAt == attempt.startedAt && first.submittedAt == attempt.submittedAt && first.total == 20)
        #expect(read.annotations.map(\.anchor) == ["q:7"] && read.annotations.map(\.range) == [TextSpan(start: 4, length: 9)])
        #expect(read.essays.map(\.id) == [essay.id] && read.essays.map(\.text) == ["An essay"])
        #expect(read.mistakes.map(\.number) == [3] && read.spelling.map(\.itemId) == ["s1-1"])
    }

    /// The file was written by the models of version 1.0.0.
    @Test func aFileOfTheLastVersionIsTakenOver() throws {
        let file = try #require(Bundle(for: Self.self).url(forResource: "Records-1.0.0", withExtension: "store"))
        try FileManager.default.copyItem(at: file, to: store)
        let database = try openDatabase()
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) == nil)

        let records = IELTSCore.RecordStore(database: database, packID: "pack")
        let attempt = try #require(records.attempts.first)
        #expect(attempt.id == UUID(uuidString: "3E57E5A0-F89A-4566-9E76-1651AB05B7BC"))
        #expect(attempt.subject == .listening && attempt.isMock && attempt.title == "Listening" && attempt.unitIds == ["l1", "l2"] && attempt.total == 20)
        #expect(attempt.responses == [1: "A", 2: "two"] && attempt.flagged == [2] && attempt.submittedAt != nil)
        #expect(records.annotations(unitID: "r1").map(\.anchor) == ["q:7"])
        #expect(records.annotations(unitID: "r1").map(\.range) == [TextSpan(start: 4, length: 9)])
        #expect(records.annotations(unitID: "r1").map(\.note) == ["Why?"] && records.annotations(unitID: "r1").map(\.quote) == ["the words"])
        #expect(records.essays.map(\.text) == ["An essay"] && records.essays[0].submittedAt == nil)
        #expect(records.mistakes.map(\.number) == [3] && records.mistakes[0].unitId == "l1")
        #expect(records.spelling.map(\.itemId) == ["s1-1"])
        database.close()
    }

    /// The first version had no anchors and quotes for annotations.
    @Test func theFirstVersionIsRead() throws {
        let container = try ModelContainer(
            for: EarlierRecords.Attempt.self, EarlierRecords.Mistake.self, FirstVersion.Annotation.self, EarlierRecords.Essay.self, EarlierRecords.SpellingRecord.self,
            configurations: ModelConfiguration(url: store))
        container.mainContext.insert(FirstVersion.Annotation(paragraph: 3))
        container.mainContext.insert(EarlierRecords.Attempt(records.attempts[0]))
        try container.mainContext.save()

        let database = try openDatabase()
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) == nil)
        let store = IELTSCore.RecordStore(database: database, packID: "pack")
        #expect(store.attempts.count == 1)
        #expect(store.annotations(unitID: "r1").map(\.anchor) == [paragraphAnchor(index: 3)])
        #expect(store.annotations(unitID: "r1").map(\.note) == ["First"])
        database.close()
    }

    @Test func aStoreThatCanNotBeReadIsTriedAgain() throws {
        try Data("This is not a store.".utf8).write(to: store)
        let database = try openDatabase()
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) != nil)
        #expect(!database.hasImported)
        #expect(database.failure == nil)

        // The app works meanwhile, and what is added stays.
        IELTSCore.RecordStore(database: database, packID: "pack").annotate(unitID: "r9", anchor: "p:0", range: TextSpan(start: 0, length: 4), in: "Some text", note: nil)
        try FileManager.default.removeItem(at: store)
        let records = records
        try save(records)
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) == nil)
        expect(records, in: database)
        #expect(IELTSCore.RecordStore(database: database, packID: "pack").annotations(unitID: "r9").count == 1)
        database.close()
    }

    /// When reading ended the app twice, it starts without them once, and then tries again.
    @Test func theAppStartsWhenReadingEndsIt() throws {
        let records = records
        try save(records)
        let database = try openDatabase()
        defaults.set(2, forKey: "InterruptedRecordImports")
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) != nil)
        #expect(!database.hasImported)
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) == nil)
        expect(records, in: database)
        database.close()
    }

    @Test func aNewUserHasNothingToTakeOver() throws {
        let database = try openDatabase()
        #expect(EarlierRecords.takeOver(from: folder, into: database, defaults: defaults) == nil)
        #expect(!database.hasImported)
        #expect(!FileManager.default.fileExists(atPath: store.path))
        database.close()
    }
}

private enum FirstVersion {
    @Model final class Annotation {
        var packID = "pack"
        var unitID = "r1"
        var paragraph: Int
        var location = 1
        var length = 2
        var note: String?
        var createdAt = Date(timeIntervalSince1970: 1_700_000_000)

        init(paragraph: Int) {
            self.paragraph = paragraph
            note = "First"
        }
    }
}
