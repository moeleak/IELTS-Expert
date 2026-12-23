import Foundation
import IELTSPackKit
import SwiftData

/// Reads and writes the records. Kept in one place so that views don't build queries themselves.
struct RecordStore {
    let context: ModelContext
    let packID: String

    static func makeContainer() throws -> ModelContainer {
        try makeContainer(directory: AppConfiguration.supportDirectory)
    }

    static func makeContainer(directory: URL) throws -> ModelContainer {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let configuration = ModelConfiguration(url: directory.appending(path: "Records.store"))
        return try ModelContainer(for: Attempt.self, Mistake.self, Annotation.self, Essay.self, SpellingRecord.self, configurations: configuration)
    }

    static func makeInMemoryContainer() throws -> ModelContainer {
        try ModelContainer(for: Attempt.self, Mistake.self, Annotation.self, Essay.self, SpellingRecord.self, configurations: ModelConfiguration(isStoredInMemoryOnly: true))
    }

    // MARK: Answering

    func attempt(_ id: UUID) -> Attempt? {
        first(FetchDescriptor<Attempt>(predicate: #Predicate { $0.id == id }))
    }

    /// The unsubmitted attempt of a practice.
    func unfinishedPractice(unitID: String) -> Attempt? {
        let packID = packID
        return practice(unitID, in: FetchDescriptor(
            predicate: #Predicate { $0.packID == packID && !$0.isMock && $0.submittedAt == nil }, sortBy: [SortDescriptor(\.updatedAt, order: .reverse)]))
    }

    /// The last practice that was submitted.
    func submittedPractice(unitID: String) -> Attempt? {
        let packID = packID
        return practice(unitID, in: FetchDescriptor(
            predicate: #Predicate { $0.packID == packID && !$0.isMock && $0.submittedAt != nil }, sortBy: [SortDescriptor(\.submittedAt, order: .reverse)]))
    }

    private func practice(_ unitID: String, in descriptor: FetchDescriptor<Attempt>) -> Attempt? {
        ((try? context.fetch(descriptor)) ?? []).first { $0.unitIDs == [unitID] }
    }

    func submit(_ attempt: Attempt, units: [ExamUnit], grade: UnitGrade) {
        attempt.submittedAt = .now
        attempt.updatedAt = .now
        attempt.correct = grade.correct
        attempt.total = grade.total
        let responses = attempt.responses
        for unit in units {
            for question in unit.questions {
                record(unit: unit, number: question.number, isCorrect: grade.results[question.number] ?? false, response: responses[question.number] ?? "")
            }
        }
        save()
    }

    private func record(unit: ExamUnit, number: Int, isCorrect: Bool, response: String) {
        let (packID, unitID) = (packID, unit.id)
        let existing = first(FetchDescriptor<Mistake>(predicate: #Predicate { $0.packID == packID && $0.unitID == unitID && $0.number == number }))
        if isCorrect {
            if let existing, existing.masteredAt == nil { existing.masteredAt = .now }
            return
        }
        let mistake = existing ?? Mistake(packID: packID, unitID: unitID, number: number, subject: unit.subject)
        if existing == nil { context.insert(mistake) }
        mistake.wrongCount += 1
        mistake.lastWrongAt = .now
        mistake.masteredAt = nil
        mistake.lastResponse = response
    }

    // MARK: Annotations

    /// Merges with overlapping highlights that have no note; those with a note stay separate.
    @discardableResult
    func annotate(unitID: String, anchor: String, range: NSRange, in content: TextContent, note: String?) -> Annotation {
        let packID = packID
        let existing = ((try? context.fetch(FetchDescriptor<Annotation>(
            predicate: #Predicate { $0.packID == packID && $0.unitID == unitID && $0.note == nil }))) ?? []).filter { $0.key == anchor }
        var merged = range
        for annotation in existing where NSIntersectionRange(annotation.range, range).length > 0 {
            if note == nil { merged = NSUnionRange(merged, annotation.range) }
            context.delete(annotation)
        }
        let annotation = Annotation(packID: packID, unitID: unitID, anchor: anchor, range: merged, quote: content.quote(merged), note: note)
        context.insert(annotation)
        save()
        return annotation
    }

    func delete(_ model: some PersistentModel) {
        context.delete(model)
        save()
    }

    // MARK: Writing

    func draft(unitID: String) -> Essay? {
        let packID = packID
        return first(FetchDescriptor<Essay>(predicate: #Predicate { $0.packID == packID && $0.unitID == unitID && $0.submittedAt == nil && !$0.isMock }))
    }

    // MARK: Spelling

    func recordSpelling(unitID: String, itemID: String, isCorrect: Bool) {
        let packID = packID
        let existing = first(FetchDescriptor<SpellingRecord>(predicate: #Predicate { $0.packID == packID && $0.itemID == itemID }))
        let record = existing ?? SpellingRecord(packID: packID, unitID: unitID, itemID: itemID)
        if existing == nil { context.insert(record) }
        record.attempts += 1
        if !isCorrect { record.mistakes += 1 }
        record.isMastered = isCorrect
        record.updatedAt = .now
        save()
    }

    /// Unit → words not yet spelled correctly.
    func spellingMistakes() -> [String: Set<String>] {
        let packID = packID
        let records = (try? context.fetch(FetchDescriptor<SpellingRecord>(predicate: #Predicate { $0.packID == packID && !$0.isMastered }))) ?? []
        return Dictionary(grouping: records, by: \.unitID).mapValues { Set($0.map(\.itemID)) }
    }

    func save() { try? context.save() }

    private func first<T: PersistentModel>(_ descriptor: FetchDescriptor<T>) -> T? {
        var descriptor = descriptor
        descriptor.fetchLimit = 1
        return try? context.fetch(descriptor).first
    }
}
