import Foundation
import IELTSCore
import SwiftData

/// The records of the versions up to 1.0, which kept them with SwiftData. Their file stays where it is, so that the user can go back to such a version. What was added there is taken over the next time.
enum EarlierRecords {
    private static let file = "Records.store"
    /// How often taking over has begun without coming to an end.
    private static let interruptionsKey = "InterruptedRecordImports"

    /// Takes over the records in a folder unless there are no new ones. Call this right after opening the database, before anything is shown.
    ///
    /// Returns a message for the user when it failed. The app can be used anyway, and tries again the next time it starts; records that were added meanwhile are kept.
    static func takeOver(from folder: URL, into database: RecordDatabase, defaults: UserDefaults = .standard) -> String? {
        failure(from: folder, into: database, defaults: defaults).map {
            String(localized: "Your earlier records couldn’t be taken over: \($0)\nThe app will try again the next time it starts. The records are still in \(folder.path).")
        }
    }

    private static func failure(from folder: URL, into database: RecordDatabase, defaults: UserDefaults) -> String? {
        let store = folder.appending(path: file)
        guard let changed = lastChange(of: store), !database.hasImported(changedAt: changed) else { return nil }

        // SwiftData ends the app when it doesn't understand a file, instead of throwing an error. The app has to start anyway, so leave the file alone for once after that.
        let interruptions = defaults.integer(forKey: interruptionsKey)
        guard interruptions < 2 else {
            defaults.removeObject(forKey: interruptionsKey)
            return String(localized: "The app closed unexpectedly while reading them.")
        }
        defaults.set(interruptions + 1, forKey: interruptionsKey)
        defer { defaults.removeObject(forKey: interruptionsKey) }

        do {
            let records = try read(store)
            guard !database.importRecords(records, changedAt: changed) else { return nil }
            defer { database.failure = nil }
            return database.failure ?? ""
        } catch {
            return error.localizedDescription
        }
    }

    /// The latest changes may still be in the second file. Nil when there is no store.
    private static func lastChange(of store: URL) -> Date? {
        guard FileManager.default.fileExists(atPath: store.path) else { return nil }
        return ["", "-wal"].compactMap { try? FileManager.default.attributesOfItem(atPath: store.path + $0)[.modificationDate] as? Date }.max()
    }

    /// Reads a copy, because SwiftData changes a file just by opening it.
    static func read(_ store: URL) throws -> ImportedRecords {
        let files = FileManager.default
        let folder = files.temporaryDirectory.appending(path: "EarlierRecords-\(UUID().uuidString)", directoryHint: .isDirectory)
        try files.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? files.removeItem(at: folder) }
        for suffix in ["", "-wal", "-shm"] where files.fileExists(atPath: store.path + suffix) {
            try files.copyItem(atPath: store.path + suffix, toPath: folder.appending(path: file).path + suffix)
        }

        let configuration = ModelConfiguration(url: folder.appending(path: file), cloudKitDatabase: .none)
        let context = ModelContext(try ModelContainer(
            for: Attempt.self, Mistake.self, Annotation.self, Essay.self, SpellingRecord.self, configurations: configuration))
        return try ImportedRecords(
            attempts: context.fetch(FetchDescriptor<Attempt>()).map(\.imported),
            mistakes: context.fetch(FetchDescriptor<Mistake>()).map(\.imported),
            annotations: context.fetch(FetchDescriptor<Annotation>()).map(\.imported),
            essays: context.fetch(FetchDescriptor<Essay>()).map(\.imported),
            spelling: context.fetch(FetchDescriptor<SpellingRecord>()).map(\.imported))
    }

    nonisolated private static func subject(_ name: String) -> IELTSCore.Subject {
        switch name {
        case "listening": .listening
        case "writing": .writing
        default: .reading
        }
    }
}

// Never change these: they describe files that exist. The names and types have to be the same as in the versions that wrote them.
extension EarlierRecords {
    @Model final class Attempt {
        @Attribute(.unique) var id: UUID
        var packID: String
        var subjectRaw: String
        var isMock: Bool
        var title: String
        var unitIDs: [String]
        var startedAt: Date
        var updatedAt: Date
        var submittedAt: Date?
        var elapsed: Double
        var responsesData: Data
        var flagged: [Int]
        var correct: Int
        var total: Int

        init(_ attempt: IELTSCore.Attempt) {
            id = attempt.id
            packID = attempt.packId
            subjectRaw = "\(attempt.subject)"
            isMock = attempt.isMock
            title = attempt.title
            unitIDs = attempt.unitIds
            startedAt = attempt.startedAt
            updatedAt = attempt.updatedAt
            submittedAt = attempt.submittedAt
            elapsed = attempt.elapsed
            responsesData = (try? JSONEncoder().encode(attempt.responses)) ?? Data()
            flagged = attempt.flagged
            correct = attempt.correct
            total = attempt.total
        }

        /// The answers are by question number. An attempt without any has no data.
        var imported: IELTSCore.Attempt {
            .init(
                id: id, packId: packID, subject: subject(subjectRaw), isMock: isMock, title: title, unitIds: unitIDs, startedAt: startedAt, updatedAt: updatedAt,
                submittedAt: submittedAt, elapsed: elapsed, responses: (try? JSONDecoder().decode([Int: String].self, from: responsesData)) ?? [:], flagged: flagged,
                correct: correct, total: total)
        }
    }

    @Model final class Mistake {
        var packID: String
        var unitID: String
        var number: Int
        var subjectRaw: String
        var wrongCount: Int
        var lastWrongAt: Date
        var masteredAt: Date?
        var lastResponse: String

        init(_ mistake: ImportedMistake) {
            packID = mistake.packId
            unitID = mistake.unitId
            number = mistake.number
            subjectRaw = "\(mistake.subject)"
            wrongCount = mistake.wrongCount
            lastWrongAt = mistake.lastWrongAt
            masteredAt = mistake.masteredAt
            lastResponse = mistake.lastResponse
        }

        var imported: ImportedMistake {
            .init(
                packId: packID, unitId: unitID, number: number, subject: subject(subjectRaw), wrongCount: wrongCount, lastWrongAt: lastWrongAt, masteredAt: masteredAt,
                lastResponse: lastResponse)
        }
    }

    @Model final class Annotation {
        var packID: String
        var unitID: String
        /// Only for annotations without an anchor.
        var paragraph: Int
        var location: Int
        var length: Int
        var note: String?
        var createdAt: Date
        // Both were added after the first version.
        var anchor: String?
        var quote: String?

        init(_ annotation: ImportedAnnotation) {
            packID = annotation.packId
            unitID = annotation.unitId
            paragraph = annotation.paragraph
            location = annotation.range.start
            length = annotation.range.length
            note = annotation.note
            createdAt = annotation.createdAt
            anchor = annotation.anchor
            quote = annotation.quote
        }

        var imported: ImportedAnnotation {
            .init(
                packId: packID, unitId: unitID, anchor: anchor, paragraph: paragraph, range: TextSpan(start: location, length: length), note: note, quote: quote,
                createdAt: createdAt)
        }
    }

    @Model final class Essay {
        @Attribute(.unique) var id: UUID
        var packID: String
        var unitID: String
        var text: String
        var startedAt: Date
        var updatedAt: Date
        var submittedAt: Date?
        var elapsed: Double
        var isMock: Bool

        init(_ essay: IELTSCore.Essay) {
            id = essay.id
            packID = essay.packId
            unitID = essay.unitId
            text = essay.text
            startedAt = essay.startedAt
            updatedAt = essay.updatedAt
            submittedAt = essay.submittedAt
            elapsed = essay.elapsed
            isMock = essay.isMock
        }

        var imported: IELTSCore.Essay {
            .init(
                id: id, packId: packID, unitId: unitID, text: text, startedAt: startedAt, updatedAt: updatedAt, submittedAt: submittedAt, elapsed: elapsed, isMock: isMock)
        }
    }

    @Model final class SpellingRecord {
        var packID: String
        var unitID: String
        var itemID: String
        var attempts: Int
        var mistakes: Int
        var isMastered: Bool
        var updatedAt: Date

        init(_ record: ImportedSpelling) {
            packID = record.packId
            unitID = record.unitId
            itemID = record.itemId
            attempts = record.attempts
            mistakes = record.mistakes
            isMastered = record.isMastered
            updatedAt = record.updatedAt
        }

        var imported: ImportedSpelling {
            .init(packId: packID, unitId: unitID, itemId: itemID, attempts: attempts, mistakes: mistakes, isMastered: isMastered, updatedAt: updatedAt)
        }
    }
}
