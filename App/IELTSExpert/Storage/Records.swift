import Foundation
import IELTSPackKit
import SwiftData

/// 一次听力或阅读作答，可以是单套练习，也可以是整套模考。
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

    /// 题号 → 作答。
    var responses: [Int: String] {
        get { (try? JSONDecoder().decode([Int: String].self, from: responsesData)) ?? [:] }
        set { responsesData = (try? JSONEncoder().encode(newValue)) ?? Data() }
    }

    var band: Double? { submittedAt == nil ? nil : BandScale.estimate(subject, correct: correct, total: total) }
}

/// 错题。之后答对会标记为已掌握，记录仍保留。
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

/// 文章中的高亮或笔记，位置以段落内的 UTF-16 偏移表示。
@Model
final class Annotation {
    var packID: String
    var unitID: String
    var paragraph: Int
    var location: Int
    var length: Int
    var note: String?
    var createdAt: Date

    init(packID: String, unitID: String, paragraph: Int, range: NSRange, note: String?) {
        self.packID = packID
        self.unitID = unitID
        self.paragraph = paragraph
        location = range.location
        length = range.length
        self.note = note
        createdAt = .now
    }

    var range: NSRange { NSRange(location: location, length: length) }
}

/// 作文。`submittedAt` 为空的是草稿，每道题最多一份；其余为历史版本。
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

/// 拼写练习中单个词的结果。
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
