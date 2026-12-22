import Foundation

/// 一套听力或阅读（对应真实考试的一个 Part / Passage）。
public struct ExamUnit: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var subject: Subject
    public var title: String
    public var titleZh: String?
    public var part: Int
    public var instructions: [Inline]
    /// 仅阅读。听力原文在 `transcripts/` 中。
    public var passage: Passage?
    /// 仅听力，包内路径。
    public var audio: String?
    public var groups: [QuestionGroup]

    public init(id: String, subject: Subject, title: String, titleZh: String?, part: Int, instructions: [Inline], passage: Passage?, audio: String?, groups: [QuestionGroup]) {
        self.id = id
        self.subject = subject
        self.title = title
        self.titleZh = titleZh
        self.part = part
        self.instructions = instructions
        self.passage = passage
        self.audio = audio
        self.groups = groups
    }

    public var questions: [Question] { groups.flatMap(\.questions) }
}

public struct Passage: Codable, Hashable, Sendable {
    public var title: String
    public var paragraphs: [Paragraph]

    public init(title: String, paragraphs: [Paragraph]) {
        self.title = title
        self.paragraphs = paragraphs
    }

    public struct Paragraph: Codable, Hashable, Sendable {
        public enum Role: String, Codable, Sendable { case body, note }
        /// `note` 是导语、小标题或脚注，没有句子索引。
        public var role: Role
        /// 段落字母，如 “A”。
        public var label: String?
        public var sentences: [Sentence]

        public init(role: Role = .body, label: String? = nil, sentences: [Sentence]) {
            self.role = role
            self.label = label
            self.sentences = sentences
        }
    }

    public struct Sentence: Codable, Hashable, Sendable {
        /// 解析用它定位原文；补回的段落为 nil。
        public var index: Int?
        public var text: String

        public init(index: Int?, text: String) {
            self.index = index
            self.text = text
        }
    }
}

public struct QuestionGroup: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var range: String
    public var instructions: [Inline]
    public var title: String?
    public var subtitle: String?
    public var body: Body
    public var questions: [Question]

    public init(id: String, range: String, instructions: [Inline], title: String?, subtitle: String?, body: Body, questions: [Question]) {
        self.id = id
        self.range = range
        self.instructions = instructions
        self.title = title
        self.subtitle = subtitle
        self.body = body
        self.questions = questions
    }

    public enum Body: Hashable, Sendable {
        case completion(content: [Block], image: String?)
        /// 选项在各题的 `options` 中。`judgement` 表示 TRUE / FALSE / NOT GIVEN 一类。
        case singleChoice(judgement: Bool)
        case multiChoice(stem: [Inline], options: [Option])
        case matching(Matching)
        /// 有图为地图题；无图为“哪一段包含以下信息”。
        case labelling(image: String?, options: [Option])
    }

    public struct Matching: Codable, Hashable, Sendable {
        public var content: [Block]
        public var options: [Option]
        public var reusable: Bool
        /// 段落标题配对，空位显示在文章段落前。
        public var headings: Bool
        public var image: String?

        public init(content: [Block], options: [Option], reusable: Bool, headings: Bool, image: String?) {
            self.content = content
            self.options = options
            self.reusable = reusable
            self.headings = headings
            self.image = image
        }
    }

    public var kind: QuestionKind {
        switch body {
        case .completion: .completion
        case .singleChoice(let judgement): judgement ? .judgement : .singleChoice
        case .multiChoice: .multiChoice
        case .matching(let matching): matching.headings ? .headings : .matching
        case .labelling(let image, _): image == nil ? .paragraphLocating : .labelling
        }
    }

    public var image: String? {
        switch body {
        case .completion(_, let image), .labelling(let image, _): image
        case .matching(let matching): matching.image
        case .singleChoice, .multiChoice: nil
        }
    }
}

extension QuestionGroup.Body: Codable {
    private enum Key: String, CodingKey { case type, content, image, judgement, stem, options, matching }
    private enum Tag: String, Codable { case completion, singleChoice, multiChoice, matching, labelling }

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: Key.self)
        switch try c.decode(Tag.self, forKey: .type) {
        case .completion:
            self = .completion(content: try c.decode([Block].self, forKey: .content), image: try c.decodeIfPresent(String.self, forKey: .image))
        case .singleChoice:
            self = .singleChoice(judgement: try c.decodeIfPresent(Bool.self, forKey: .judgement) ?? false)
        case .multiChoice:
            self = .multiChoice(stem: try c.decode([Inline].self, forKey: .stem), options: try c.decode([Option].self, forKey: .options))
        case .matching:
            self = .matching(try c.decode(QuestionGroup.Matching.self, forKey: .matching))
        case .labelling:
            self = .labelling(image: try c.decodeIfPresent(String.self, forKey: .image), options: try c.decode([Option].self, forKey: .options))
        }
    }

    public func encode(to encoder: any Encoder) throws {
        var c = encoder.container(keyedBy: Key.self)
        switch self {
        case .completion(let content, let image):
            try c.encode(Tag.completion, forKey: .type)
            try c.encode(content, forKey: .content)
            try c.encodeIfPresent(image, forKey: .image)
        case .singleChoice(let judgement):
            try c.encode(Tag.singleChoice, forKey: .type)
            try c.encode(judgement, forKey: .judgement)
        case .multiChoice(let stem, let options):
            try c.encode(Tag.multiChoice, forKey: .type)
            try c.encode(stem, forKey: .stem)
            try c.encode(options, forKey: .options)
        case .matching(let matching):
            try c.encode(Tag.matching, forKey: .type)
            try c.encode(matching, forKey: .matching)
        case .labelling(let image, let options):
            try c.encode(Tag.labelling, forKey: .type)
            try c.encodeIfPresent(image, forKey: .image)
            try c.encode(options, forKey: .options)
        }
    }
}

public struct Option: Codable, Hashable, Sendable {
    public var label: String
    public var text: String

    public init(label: String, text: String) {
        self.label = label
        self.text = text
    }
}

public struct Question: Codable, Hashable, Identifiable, Sendable {
    public var id: String
    public var number: Int
    public var prompt: [Inline]
    /// 仅单选题；其他题型的选项由题组共用。
    public var options: [Option]
    /// 任一匹配即正确。选择类为选项标签。
    public var answers: [String]
    public var explanations: [Explanation]
    /// 答案所在句子的首尾索引（含两端）。
    public var evidence: [Int]?
    /// 标题配对题对应 `passage.paragraphs` 的下标。
    public var paragraph: Int?

    public init(id: String, number: Int, prompt: [Inline], options: [Option], answers: [String], explanations: [Explanation], evidence: [Int]?, paragraph: Int?) {
        self.id = id
        self.number = number
        self.prompt = prompt
        self.options = options
        self.answers = answers
        self.explanations = explanations
        self.evidence = evidence
        self.paragraph = paragraph
    }

    public var evidenceRange: ClosedRange<Int>? {
        guard let evidence, let first = evidence.first, let last = evidence.last, first <= last else { return nil }
        return first...last
    }
}

public struct Explanation: Codable, Hashable, Sendable {
    public enum Kind: String, Codable, Sendable {
        case analysis, quote, trap
    }
    public var kind: Kind
    public var text: String

    public init(kind: Kind, text: String) {
        self.kind = kind
        self.text = text
    }
}
