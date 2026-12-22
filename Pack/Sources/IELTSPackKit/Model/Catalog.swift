import Foundation

public struct PackManifest: Codable, Hashable, Sendable {
    public static let currentSchema = 1

    /// Stays the same when the pack is rebuilt; records are linked by it.
    public var packID: String
    public var contentVersion: String
    public var schemaVersion: Int
    public var title: String
    public var createdAt: String
    public var counts: Counts

    public struct Counts: Codable, Hashable, Sendable {
        public var listening = 0
        public var reading = 0
        public var writing = 0
        public var spelling = 0
        public var recall = 0
        public var questions = 0
        public var media = 0
        public init() {}
    }

    public init(packID: String, contentVersion: String, title: String, createdAt: String, counts: Counts) {
        self.packID = packID
        self.contentVersion = contentVersion
        self.schemaVersion = Self.currentSchema
        self.title = title
        self.createdAt = createdAt
        self.counts = counts
    }
}

public enum Subject: String, Codable, Hashable, Sendable, CaseIterable {
    case listening, reading, writing
}

public enum QuestionKind: String, Codable, Hashable, Sendable, CaseIterable {
    case completion, singleChoice, judgement, multiChoice, matching, headings, labelling, paragraphLocating
}

/// The catalog read at launch, with only the summaries that lists need.
public struct Catalog: Codable, Sendable {
    public var albums: [Album]
    public var exams: [ExamSummary]
    public var writing: [WritingSummary]
    public var spelling: [DrillSummary]
    public var recall: [DrillSummary]
    /// The opening and closing audio of a listening mock exam.
    public var introAudio: String?
    public var outroAudio: String?

    public init(albums: [Album], exams: [ExamSummary], writing: [WritingSummary], spelling: [DrillSummary], recall: [DrillSummary], introAudio: String?, outroAudio: String?) {
        self.albums = albums
        self.exams = exams
        self.writing = writing
        self.spelling = spelling
        self.recall = recall
        self.introAudio = introAudio
        self.outroAudio = outroAudio
    }
}

public struct Album: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var title: String
    public var subject: Subject
    public var unitIDs: [String]

    public init(id: String, title: String, subject: Subject, unitIDs: [String]) {
        self.id = id
        self.title = title
        self.subject = subject
        self.unitIDs = unitIDs
    }
}

public struct ExamSummary: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var subject: Subject
    public var title: String
    public var titleZh: String?
    public var part: Int
    public var questionCount: Int
    public var kinds: [QuestionKind]
    /// The average accuracy given by the original data, 0–100.
    public var averageAccuracy: Double?
    /// The media paths this unit needs, which are downloaded in advance when the pack is online.
    public var media: [String]

    public init(id: String, subject: Subject, title: String, titleZh: String?, part: Int, questionCount: Int, kinds: [QuestionKind], averageAccuracy: Double?, media: [String]) {
        self.id = id
        self.subject = subject
        self.title = title
        self.titleZh = titleZh
        self.part = part
        self.questionCount = questionCount
        self.kinds = kinds
        self.averageAccuracy = averageAccuracy
        self.media = media
    }
}

public struct WritingSummary: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var title: String
    public var titleZh: String?
    public var task: Int
    public var category: WritingTask.Category
    public var topic: String?

    public init(id: String, title: String, titleZh: String?, task: Int, category: WritingTask.Category, topic: String?) {
        self.id = id
        self.title = title
        self.titleZh = titleZh
        self.task = task
        self.category = category
        self.topic = topic
    }
}

/// The summary shared by spelling and recall lists.
public struct DrillSummary: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var subject: Subject
    public var title: String
    public var titleZh: String?
    public var part: Int?
    public var itemCount: Int

    public init(id: String, subject: Subject, title: String, titleZh: String?, part: Int?, itemCount: Int) {
        self.id = id
        self.subject = subject
        self.title = title
        self.titleZh = titleZh
        self.part = part
        self.itemCount = itemCount
    }
}
