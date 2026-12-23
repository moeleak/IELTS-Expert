import Foundation
import IELTSPackKit
import SwiftData

/// A listening or reading attempt, either a single unit or a whole mock exam.
@Model
final class Attempt {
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

    init(packID: String, subject: Subject, isMock: Bool, title: String, unitIDs: [String], total: Int) {
        id = UUID()
        self.packID = packID
        subjectRaw = subject.rawValue
        self.isMock = isMock
        self.title = title
        self.unitIDs = unitIDs
        startedAt = .now
        updatedAt = .now
        elapsed = 0
        responsesData = Data()
        flagged = []
        correct = 0
        self.total = total
    }

    var subject: Subject { Subject(rawValue: subjectRaw) ?? .reading }

    /// Question number → answer.
    var responses: [Int: String] {
        get { (try? JSONDecoder().decode([Int: String].self, from: responsesData)) ?? [:] }
        set { responsesData = (try? JSONEncoder().encode(newValue)) ?? Data() }
    }

    var isEmpty: Bool { responses.isEmpty && flagged.isEmpty }

    var band: Double? { submittedAt == nil ? nil : BandScale.estimate(subject, correct: correct, total: total) }
}

/// A mistake. Answering correctly later marks it as mastered; the record is kept.
@Model
final class Mistake {
    var packID: String
    var unitID: String
    var number: Int
    var subjectRaw: String
    var wrongCount: Int
    var lastWrongAt: Date
    var masteredAt: Date?
    var lastResponse: String

    init(packID: String, unitID: String, number: Int, subject: Subject) {
        self.packID = packID
        self.unitID = unitID
        self.number = number
        subjectRaw = subject.rawValue
        wrongCount = 0
        lastWrongAt = .now
        lastResponse = ""
    }
}

/// A highlight or note; its position is stored as UTF-16 offsets within the text.
@Model
final class Annotation {
    var packID: String
    var unitID: String
    var paragraph: Int
    var location: Int
    var length: Int
    var note: String?
    var createdAt: Date
    /// Where the text is within the unit. Version 1.0 only recorded passage paragraphs and left this empty.
    var anchor: String?
    /// The quoted text, shown in the list of notes.
    var quote: String?

    init(packID: String, unitID: String, anchor: String, range: NSRange, quote: String, note: String?) {
        self.packID = packID
        self.unitID = unitID
        self.anchor = anchor
        self.quote = quote
        paragraph = -1
        location = range.location
        length = range.length
        self.note = note
        createdAt = .now
    }

    var range: NSRange { NSRange(location: location, length: length) }
    var key: String { anchor ?? Self.key(paragraph: paragraph) }

    nonisolated static func key(paragraph: Int) -> String { ReadingOrder.paragraph(paragraph) }
}

/// An essay. A draft has no `submittedAt` and there is at most one per task; the others are previous versions.
@Model
final class Essay {
    @Attribute(.unique) var id: UUID
    var packID: String
    var unitID: String
    var text: String
    var startedAt: Date
    var updatedAt: Date
    var submittedAt: Date?
    var elapsed: Double
    var isMock: Bool

    init(packID: String, unitID: String, text: String = "", isMock: Bool = false) {
        id = UUID()
        self.packID = packID
        self.unitID = unitID
        self.text = text
        startedAt = .now
        updatedAt = .now
        elapsed = 0
        self.isMock = isMock
    }
}

/// The result of a single word in the spelling drill.
@Model
final class SpellingRecord {
    var packID: String
    var unitID: String
    var itemID: String
    var attempts: Int
    var mistakes: Int
    var isMastered: Bool
    var updatedAt: Date

    init(packID: String, unitID: String, itemID: String) {
        self.packID = packID
        self.unitID = unitID
        self.itemID = itemID
        attempts = 0
        mistakes = 0
        isMastered = false
        updatedAt = .now
    }
}
