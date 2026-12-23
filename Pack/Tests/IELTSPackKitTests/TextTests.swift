import Testing
@testable import IELTSPackKit

@Suite struct DictationTests {
    @Test func ignoresCaseAndPunctuation() {
        #expect(Dictation.compare("first you have some time", with: "First, you have some time.").allSatisfy { $0.state == .correct })
    }

    @Test func marksMissedAndExtraWords() {
        let result = Dictation.compare("the big cat on mat", with: "The cat sat on the mat.")
        #expect(result.filter { $0.state == .missed }.map(\.text) == ["sat", "the"])
        #expect(result.filter { $0.state == .extra }.map(\.text) == ["big"])
        #expect(Dictation.compare("", with: "One two").map(\.state) == [.missed, .missed])
    }
}

@Suite struct WordCounterTests {
    @Test(arguments: [("", 0), ("  \n ", 0), ("One two\nthree", 3), ("well-known facts – 25% of them", 5), ("It's fine .", 2)])
    func counts(text: String, expected: Int) { #expect(WordCounter.count(text) == expected) }
}

@Suite struct ReadingOrderTests {
    @Test func notesFollowTheTextFromTopToBottom() {
        let passage = Passage(title: "Title", paragraphs: (0..<12).map { _ in .init(sentences: [.init(index: nil, text: "Text")]) })
        func question(_ id: String, _ number: Int) -> Question { Question(id: id, number: number, prompt: [], options: [], answers: [], explanations: [], evidence: nil, paragraph: nil) }
        // Identifiers are in the opposite order of the questions, as they are in real packs now and then.
        let groups = [
            QuestionGroup(id: "g9", range: "1", instructions: [], title: nil, subtitle: nil, body: .completion(content: [], image: nil), questions: [question("q9", 1)]),
            QuestionGroup(id: "g1", range: "2–3", instructions: [], title: nil, subtitle: nil, body: .singleChoice(judgement: false), questions: [question("q8", 2), question("q2", 3)]),
        ]
        let unit = ExamUnit(id: "u", subject: .reading, title: "", titleZh: nil, part: 1, instructions: [], passage: passage, audio: nil, groups: groups)
        let expected: [(anchor: String, location: Int)] = [
            ("title", 0), ("paragraph/2", 5), ("paragraph/2", 40), ("paragraph/10", 0),
            ("g9/instructions", 0), ("g9/content/2/1.0", 0), ("g9/content/2/10.0", 0), ("g9/content/11", 0),
            ("g1/instructions", 3), ("q8/prompt", 0), ("q8/option/A", 0), ("q8/option/B", 0), ("q2/prompt", 0), ("unknown", 0),
        ]
        let sorted = ReadingOrder(unit).sorted(expected.reversed())
        #expect(sorted.map { "\($0.anchor) \($0.location)" } == expected.map { "\($0.anchor) \($0.location)" })
    }

    @Test func writingPromptsAreSortedByNumber() {
        let sorted = ReadingOrder().sorted([("prompt/10", 0), ("prompt/9", 7), ("prompt/9", 1)])
        #expect(sorted.map(\.location) == [1, 7, 0])
    }
}

extension ReadingOrder {
    fileprivate func sorted(_ positions: [(anchor: String, location: Int)]) -> [(anchor: String, location: Int)] { positions.sorted { precedes($0, $1) } }
}
