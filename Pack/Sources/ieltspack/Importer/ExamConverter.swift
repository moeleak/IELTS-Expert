import Foundation
import IELTSPackKit

/// Combines a raw exam and its answers into an `ExamUnit`.
struct ExamConverter {
    struct Result: Sendable {
        var unit: ExamUnit
        var transcript: Transcript?
        var media: [String: String] // Path inside the pack → path under data/assets
        var report: ImportReport
    }

    private let raw: RawExam
    private let answers: [String: String]
    private var html = HTMLConverter()
    private var report = ImportReport()
    private var media: [String: String] = [:]

    static func convert(_ raw: RawExam, answers: RawAnswers, titleZh: String?) throws -> Result {
        var converter = ExamConverter(raw: raw, answers: answers)
        return try converter.run(titleZh: titleZh)
    }

    private init(raw: RawExam, answers: RawAnswers) {
        self.raw = raw
        self.answers = Dictionary(answers.details.map { ($0.questionId, $0.rightAnswer) }, uniquingKeysWith: { first, _ in first })
    }

    private var name: String { "\(raw.title) (\(raw.id))" }

    private mutating func run(titleZh: String?) throws -> Result {
        guard let subject = Subject(rawValue: raw.channel), raw.parts.count == 1, let part = raw.parts.first,
              let number = part.label.split(separator: " ").last.flatMap({ Int($0) })
        else { throw ImportError.unexpected("\(name): unknown subject or part") }
        guard let articleJSON = part.articleJson else { throw ImportError.unexpected("\(name): no passage") }
        let article = try JSONDecoder().decode(RawArticle.self, from: Data(articleJSON.utf8))

        var passage: Passage?
        var positions: [Int] = []
        var transcript: Transcript?
        var audio: String?
        if subject == .reading {
            let title = [part.title, article.title, raw.title].compactMap { $0?.trimmingCharacters(in: .whitespacesAndNewlines) }.first { !$0.isEmpty } ?? raw.title
            let built = PassageBuilder.build(segments: article.segments, article: part.article, fallbackTitle: title)
            passage = built.passage
            positions = built.positions
        } else {
            transcript = Self.transcript(article)
            guard let url = part.audioUrl else { throw ImportError.unexpected("\(name): no audio") }
            audio = try addMedia(url)
        }

        let sentences = passage.map { Set($0.paragraphs.flatMap { $0.sentences.compactMap(\.index) }) } ?? Set(article.segments.flatMap { $0.sentences.map(\.index) })
        let groups = try part.groups.map { try convert($0, passage: passage, positions: positions, sentences: sentences) }
        if let current = passage { passage = withoutSpoilers(current, groups: groups) }
        let unit = ExamUnit(
            id: raw.id, subject: subject, title: raw.title.trimmingCharacters(in: .whitespaces), titleZh: titleZh, part: number,
            instructions: html.inlines(from: part.description ?? ""), passage: passage, audio: audio, groups: groups)
        report.absorb(html)
        return Result(unit: unit, transcript: transcript, media: media, report: report)
    }

    // MARK: Question groups

    private mutating func convert(_ group: RawExam.Group, passage: Passage?, positions: [Int], sentences: Set<Int>) throws -> QuestionGroup {
        let content = html.blocks(from: group.contentHtml ?? "")
        let image = try group.imageUrl.flatMap { $0.isEmpty ? nil : $0 }.map { try addMedia($0) }
        let shared = Self.options(group.options) ?? group.questions.lazy.compactMap { Self.options($0.options) }.first ?? []
        let isHeadings = group.questions.allSatisfy { $0.headingParagraphIndex != nil }

        let body: QuestionGroup.Body
        switch group.type {
        case "fill-in-the-blank":
            body = .completion(content: content, image: image)
        case "single-choice":
            body = .singleChoice(judgement: shared.contains { $0.text.uppercased() == "NOT GIVEN" })
        case "multiple-choice":
            guard Set(group.questions.map { PassageBuilder.collapse($0.question ?? "") }).count == 1 else { throw ImportError.unexpected("\(name): the prompts of a multiple-choice question differ") }
            body = .multiChoice(stem: html.inlines(from: group.questions[0].question ?? ""), options: shared)
        case "matching":
            body = .matching(.init(content: content, options: shared, reusable: group.reuse == "1", headings: isHeadings, image: image))
        case "map":
            body = .labelling(image: image, options: shared)
        default:
            throw ImportError.unexpected("\(name): unknown question kind \(group.type)")
        }

        if case .completion = body, content.blanks.isEmpty { report.problems.append("\(name) \(group.qRange): no blanks") }
        let numbers = group.questions.compactMap { Int($0.qNumber) }
        if !content.isEmpty, content.blanks.sorted() != numbers.sorted() {
            report.problems.append("\(name) \(group.qRange): the blanks \(content.blanks) don’t match the question numbers")
        }

        let isChoice = group.type != "fill-in-the-blank"
        let questions = try group.questions.map { question -> Question in
            guard let number = Int(question.qNumber) else { throw ImportError.unexpected("\(name): invalid question number \(question.qNumber)") }
            let own = group.type == "single-choice" ? Self.options(question.options) ?? shared : []
            return Question(
                id: question.id, number: number, prompt: html.inlines(from: question.question ?? ""), options: own,
                answers: acceptedAnswers(question, options: isChoice ? (own.isEmpty ? shared : own) : nil),
                explanations: question.analyses.compactMap(Self.explanation),
                evidence: evidence(question, sentences: sentences),
                paragraph: isHeadings ? headingParagraph(question, passage: passage, positions: positions) : nil)
        }
        func clean(_ text: String?) -> String? {
            text.map(PassageBuilder.collapse).flatMap { $0.isEmpty ? nil : $0 }
        }
        return QuestionGroup(
            id: group.id, range: group.qRange, instructions: html.inlines(from: group.description),
            title: clean(group.title), subtitle: clean(group.subtitle), body: body, questions: questions)
    }

    /// Writes choice answers the way the options do (the raw data has "V" for "v").
    private mutating func acceptedAnswers(_ question: RawExam.RawQuestion, options: [Option]?) -> [String] {
        guard let raw = answers[question.id]?.trimmingCharacters(in: .whitespacesAndNewlines), !raw.isEmpty else {
            report.problems.append("\(name) question \(question.qNumber): no answer")
            return []
        }
        guard let options else {
            return raw.split(separator: "|").map { PassageBuilder.collapse(String($0)) }.filter { !$0.isEmpty }
        }
        if options.contains(where: { $0.label == raw }) { return [raw] }
        if let option = options.first(where: { $0.label.lowercased() == raw.lowercased() }) {
            report.fixes.append("\(name) question \(question.qNumber): answer \(raw) changed to option \(option.label)")
            return [option.label]
        }
        report.problems.append("\(name) question \(question.qNumber): answer \(raw) is not an option")
        return [raw]
    }

    private mutating func headingParagraph(_ question: RawExam.RawQuestion, passage: Passage?, positions: [Int]) -> Int? {
        guard let index = question.headingParagraphIndex, let passage else { return nil }
        // When the prompt says "Paragraph C", trust that letter.
        if let label = (question.question ?? "").firstMatch(of: /(?:Paragraph|Section)\s+([A-Z])\b/)?.output.1,
           let position = passage.paragraphs.firstIndex(where: { $0.label == String(label) }) {
            if positions.indices.contains(index - 1), positions[index - 1] != position {
                report.fixes.append("\(name) question \(question.qNumber): heading moved to paragraph \(label)")
            }
            return position
        }
        guard positions.indices.contains(index - 1) else {
            report.problems.append("\(name) question \(question.qNumber): invalid paragraph index \(index)")
            return nil
        }
        return positions[index - 1]
    }

    private mutating func evidence(_ question: RawExam.RawQuestion, sentences: Set<Int>) -> [Int]? {
        let numbers = (question.sentenceIndex ?? "").split(separator: "-").compactMap { Int($0) }
        guard let first = numbers.first, let last = numbers.last else { return nil }
        // Sentences that only held a paragraph letter were merged into its label; shrink the range to the sentences that remain.
        let kept = sentences.filter { first <= $0 && $0 <= last }
        guard let lower = kept.min(), let upper = kept.max() else {
            report.problems.append("\(name) question \(question.qNumber): invalid sentence index \(question.sentenceIndex ?? "")")
            return nil
        }
        return [lower, upper]
    }

    /// A few passages have subheadings that are the options of the heading question; remove them so that they don't give the answers away.
    private mutating func withoutSpoilers(_ passage: Passage, groups: [QuestionGroup]) -> Passage {
        let options = groups.flatMap { group -> [String] in
            if case .matching(let matching) = group.body, matching.headings { matching.options.map(\.text) } else { [] }
        }
        var passage = passage
        for i in passage.paragraphs.indices where passage.paragraphs[i].role == .note {
            let text = passage.paragraphs[i].sentences[0].text
            guard let range = options.lazy.compactMap({ text.range(of: $0, options: .caseInsensitive) }).first else { continue }
            let rest = text.replacingCharacters(in: range, with: "").trimmingCharacters(in: CharacterSet(charactersIn: " -–—:."))
            passage.paragraphs[i].sentences[0].text = rest
            report.fixes.append("\(name): removed the subheading “\(text)”, which is an option of the heading question")
        }
        return passage
    }

    private static func options(_ raw: [RawExam.RawOption]?) -> [Option]? {
        guard let raw, !raw.isEmpty else { return nil }
        return raw.map { Option(label: $0.optionNum.trimmingCharacters(in: .whitespaces), text: PassageBuilder.collapse($0.optionContent ?? "")) }
    }

    private static func explanation(_ raw: RawExam.RawQuestion.Analysis) -> Explanation? {
        let text = raw.content.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return nil }
        let label = (raw.labelsOne ?? "") + (raw.labelsTwo ?? "")
        let kind: Explanation.Kind = label.contains("干扰") ? .trap : label.contains("句子") ? .quote : .analysis
        return Explanation(kind: kind, text: text)
    }

    // MARK: Passage and media

    private static func transcript(_ article: RawArticle) -> Transcript {
        func milliseconds(_ seconds: Double) -> Int { Int((seconds * 1000).rounded()) }
        var speakers: [String: Int] = [:]
        return Transcript(segments: article.segments.map { segment in
            let id = segment.speaker?.id ?? ""
            let speaker = speakers[id] ?? speakers.count + 1
            speakers[id] = speaker
            let words = Dictionary(grouping: (segment.words ?? []).filter { !$0.text.allSatisfy(\.isWhitespace) }, by: \.sentence)
            return .init(speaker: speaker, sentences: segment.sentences.map { sentence in
                let own = (words[sentence.index] ?? []).map { Transcript.Word(text: $0.text, start: milliseconds($0.start), end: milliseconds($0.end)) }
                return .init(
                    index: sentence.index, text: PassageBuilder.collapse(sentence.text),
                    start: sentence.start.map(milliseconds) ?? own.first?.start ?? 0,
                    end: sentence.end.map(milliseconds) ?? own.last?.end ?? 0, words: own)
            })
        })
    }

    private mutating func addMedia(_ url: String) throws -> String {
        let (path, source) = try MediaPath.resolve(url)
        media[path] = source
        return path
    }
}

enum ImportError: Error, CustomStringConvertible {
    case unexpected(String)
    var description: String { switch self { case .unexpected(let message): message } }
}

enum MediaPath {
    /// `…/practice/part/<id>/part-exam-audio/<file>` → `media/part/<id>/<file>`
    static func resolve(_ reference: String) throws -> (path: String, source: String) {
        guard let start = reference.range(of: "practice/") else { throw ImportError.unexpected("unknown media address: \(reference)") }
        let source = String(reference[start.lowerBound...].prefix { $0 != "?" })
        let parts = source.split(separator: "/").map(String.init)
        guard parts.count == 5, !parts.contains("..") else { throw ImportError.unexpected("unknown media address: \(reference)") }
        let owner = parts[1] == "listening-guidance-audio" ? "guidance" : parts[1]
        return ("media/\(owner)/\(parts[2])/\(parts[4])", source)
    }

    static func kind(_ path: String) -> PackEntry.Kind {
        switch (path as NSString).pathExtension.lowercased() {
        case "mp3": .audio
        case "png", "jpg", "jpeg": .image
        default: .other
        }
    }
}
