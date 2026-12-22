import Foundation

public struct WritingTask: Codable, Hashable, Identifiable, Sendable {
    public enum Category: String, Codable, Hashable, Sendable, CaseIterable {
        case dataChart, map, process, diagram
        case opinion, discussion, report, mixed, comparison, advantageDisadvantage
    }

    public var id: String
    public var title: String
    public var titleZh: String?
    /// 1 为小作文，2 为大作文。
    public var task: Int
    public var category: Category
    public var topic: String?
    public var prompt: [String]
    public var image: String?

    public init(id: String, title: String, titleZh: String?, task: Int, category: Category, topic: String?, prompt: [String], image: String?) {
        self.id = id
        self.title = title
        self.titleZh = titleZh
        self.task = task
        self.category = category
        self.topic = topic
        self.prompt = prompt
        self.image = image
    }

    public var minutes: Int { task == 1 ? 20 : 40 }
    public var minimumWords: Int { task == 1 ? 150 : 250 }
}

public struct SpellingSet: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var title: String
    public var titleZh: String?
    public var part: Int?
    public var items: [Item]

    public init(id: String, title: String, titleZh: String?, part: Int?, items: [Item]) {
        self.id = id
        self.title = title
        self.titleZh = titleZh
        self.part = part
        self.items = items
    }

    public struct Item: Codable, Hashable, Identifiable, Sendable {
        public var id: String
        public var number: Int
        public var prefix: String
        public var suffix: String
        public var answers: [String]
        public var meaning: String?
        public var translation: String?
        public var wordAudio: String?
        public var sentenceAudio: String?

        public init(id: String, number: Int, prefix: String, suffix: String, answers: [String], meaning: String?, translation: String?, wordAudio: String?, sentenceAudio: String?) {
            self.id = id
            self.number = number
            self.prefix = prefix
            self.suffix = suffix
            self.answers = answers
            self.meaning = meaning
            self.translation = translation
            self.wordAudio = wordAudio
            self.sentenceAudio = sentenceAudio
        }
    }
}

/// 只有答案句或梗概的机经。
public struct RecallDocument: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var subject: Subject
    public var title: String
    public var titleZh: String?
    public var part: Int?
    public var sections: [Section]

    public init(id: String, subject: Subject, title: String, titleZh: String?, part: Int?, sections: [Section]) {
        self.id = id
        self.subject = subject
        self.title = title
        self.titleZh = titleZh
        self.part = part
        self.sections = sections
    }

    public struct Section: Codable, Hashable, Sendable {
        public var title: String?
        public var entries: [Entry]
        public init(title: String?, entries: [Entry]) {
            self.title = title
            self.entries = entries
        }
    }

    /// 英文与译文成对；原文没有对应翻译时只有其中一个。
    public struct Entry: Codable, Hashable, Sendable {
        public var english: String?
        public var chinese: String?
        public init(english: String?, chinese: String?) {
            self.english = english
            self.chinese = chinese
        }
    }
}
