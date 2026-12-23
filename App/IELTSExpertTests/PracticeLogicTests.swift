import Foundation
import IELTSPackKit
import Testing
@testable import IELTSExpert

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

@Suite struct SpellingDrillTests {
    private func entry(_ word: String) -> SpellingDrill.Entry {
        .init(unitID: "u", item: .init(id: word, number: 1, prefix: "", suffix: "", answers: [word], meaning: nil, translation: nil, wordAudio: nil, sentenceAudio: nil))
    }

    @Test func missedWordsReturnUntilCorrect() {
        var drill = SpellingDrill([entry("France"), entry("director")])
        #expect(drill.check("Frence") == false)
        #expect(drill.check("France") == nil)
        drill.advance()
        #expect(drill.current?.id == "director")
        #expect(drill.check(" Director ") == true)
        #expect(drill.finishedCount == 1)
        drill.advance()
        #expect(drill.current?.id == "France")
        #expect(drill.check("france") == true)
        drill.advance()
        #expect(drill.current == nil)
        #expect(drill.finishedCount == 2 && drill.firstTryCount == 1)
    }
}

@Suite struct MockPaperTests {
    private let exams = (1...4).flatMap { part in
        ["a", "b"].map { ExamSummary(id: "\($0)\(part)", subject: .listening, title: "", titleZh: nil, part: part, questionCount: 10, kinds: [], averageAccuracy: nil, media: []) }
    }

    @Test func picksOneUnattemptedUnitPerPart() {
        var generator = SystemRandomNumberGenerator()
        for _ in 0..<20 {
            #expect(MockPaper.random(.listening, exams: exams, attempted: ["a1", "b2", "a3", "a4", "b4"], using: &generator)?.prefix(3) == ["b1", "a2", "b3"])
        }
        #expect(MockPaper.random(.reading, exams: exams, attempted: [], using: &generator) == nil)
    }
}

@Suite struct WordCounterTests {
    @Test(arguments: [("", 0), ("  \n ", 0), ("One two\nthree", 3), ("well-known facts – 25% of them", 5), ("It's fine .", 2)])
    func counts(text: String, expected: Int) { #expect(WordCounter.count(text) == expected) }
}

@Suite struct ParagraphContentTests {
    @Test func mapsSentencesToUTF16Ranges() {
        let content = ParagraphContent(.init(sentences: [.init(index: 4, text: "Tea ☕️ first."), .init(index: 5, text: "Then milk."), .init(index: 6, text: "End.")]))
        #expect(content.text == "Tea ☕️ first. Then milk. End.")
        #expect(content.range(of: 5...6).map { (content.text as NSString).substring(with: $0) } == "Then milk. End.")
        #expect(content.range(of: 9...12) == nil)
    }
}

@MainActor
@Suite struct ExamSessionTests {
    private func question(_ number: Int, _ answers: [String]) -> Question {
        Question(id: "\(number)", number: number, prompt: [], options: [], answers: answers, explanations: [], evidence: nil, paragraph: nil)
    }

    private func unit(_ id: String, _ groups: [QuestionGroup]) -> ExamUnit {
        ExamUnit(id: id, subject: .reading, title: id, titleZh: nil, part: 1, instructions: [], passage: nil, audio: nil, groups: groups)
    }

    private func matchingGroup(reusable: Bool) -> QuestionGroup {
        let options = ["A", "B", "C"].map { Option(label: $0, text: $0) }
        let matching = QuestionGroup.Matching(content: [], options: options, reusable: reusable, headings: false, image: nil)
        return QuestionGroup(id: "m", range: "1–2", instructions: [], title: nil, subtitle: nil, body: .matching(matching), questions: [question(1, ["A"]), question(2, ["B"])])
    }

    private var multiGroup: QuestionGroup {
        let options = ["A", "B", "C", "D"].map { Option(label: $0, text: $0) }
        return QuestionGroup(id: "c", range: "3–4", instructions: [], title: nil, subtitle: nil, body: .multiChoice(stem: [], options: options), questions: [question(3, ["B"]), question(4, ["D"])])
    }

    @Test func movingAnOptionClearsItsOldSlot() {
        let group = matchingGroup(reusable: false)
        let session = ExamSession(units: [unit("u", [group])])
        session.place("A", at: 1, in: group, reusable: false)
        session.place("A", at: 2, in: group, reusable: false)
        #expect(session.responses == [2: "A"])
        session.place("A", at: 1, in: group, reusable: true)
        #expect(session.responses == [1: "A", 2: "A"])
    }

    @Test func multiChoiceStopsAtLimitAndScoresAsSet() {
        let group = multiGroup
        let session = ExamSession(units: [unit("u", [group])])
        for label in ["D", "A", "C"] { session.toggle(label, in: group) }
        #expect(session.chosenLabels(in: group) == ["A", "D"])
        session.toggle("A", in: group)
        session.toggle("B", in: group)
        #expect(session.submit().correct == 2)
        session.toggle("B", in: group)
        #expect(session.chosenLabels(in: group) == ["B", "D"], "answers are final after submitting")
    }

    @Test func currentQuestionFollowsTheCursor() {
        let session = ExamSession(units: [unit("u", [matchingGroup(reusable: false), multiGroup])])
        session.type("one", in: 1, hasCursor: true)
        // Tab: the next field takes the cursor, then the previous one writes its text again.
        session.current = 2
        session.type("one", in: 1, hasCursor: false)
        #expect(session.current == 2 && session.responses == [1: "one"])
        // The previous field finishes the text of an input method only when it loses the cursor.
        session.type("ones", in: 1, hasCursor: false)
        #expect(session.current == 2 && session.responses == [1: "ones"])
        // Unchanged text doesn't take the current question away from one without a field.
        session.current = 3
        session.type("ones", in: 1, hasCursor: true)
        #expect(session.current == 3)
        session.type("", in: 1, hasCursor: true)
        #expect(session.current == 1 && session.responses.isEmpty)
        session.current = 3
        session.move(by: 1, from: 1)
        #expect(session.current == 2)
    }

    @Test func navigationCrossesUnits() {
        let session = ExamSession(units: [unit("a", [matchingGroup(reusable: false)]), unit("b", [multiGroup])])
        session.go(to: 2)
        session.move(by: 1)
        #expect(session.unitIndex == 1 && session.current == 3)
        session.move(by: 5)
        #expect(session.current == 3)
        session.show(unit: 0)
        #expect(session.current == 1)
    }

    @Test func timeLimitEndsTheExam() {
        let session = ExamSession(units: [unit("u", [multiGroup])], isMock: true, timeLimit: 10, elapsed: 7)
        #expect(!session.advance(by: 2))
        #expect(session.remaining == 1)
        #expect(session.advance(by: 2))
        session.submit()
        #expect(!session.advance(by: 2) && session.elapsed == 11)
    }
}

@MainActor @Suite struct ComputerExamTests {
    private func question(_ number: Int) -> Question {
        Question(id: "q\(number)", number: number, prompt: [], options: [], answers: ["a"], explanations: [], evidence: nil, paragraph: nil)
    }

    private func unit() -> ExamUnit {
        let options = ["A", "B", "C"].map { Option(label: $0, text: "") }
        return ExamUnit(id: "u", subject: .reading, title: "", titleZh: nil, part: 1, instructions: [], passage: nil, audio: nil, groups: [
            QuestionGroup(id: "g1", range: "", instructions: [.text("Choose the correct person, A–C.", [])], title: nil, subtitle: nil,
                          body: .matching(.init(content: [], options: options, reusable: false, headings: false, image: nil)), questions: [question(1), question(2)]),
            QuestionGroup(id: "g2", range: "", instructions: [.text("Choose TWO correct answers.", [])], title: nil, subtitle: nil,
                          body: .multiChoice(stem: [], options: options), questions: [question(3), question(4)]),
        ])
    }

    @Test func multiChoiceNumbersShareOneMarker() {
        #expect(unit().markers.map(\.label) == ["1", "2", "3–4"])
        #expect(unit().groups.map(\.showsOptionLetters) == [true, false])
    }

    @Test func arrowsMoveByMarker() {
        let session = ExamSession(units: [unit()])
        #expect(!session.canStep(by: -1))
        session.step(by: 1)
        session.step(by: 1)
        #expect(session.current == 3)
        #expect(!session.canStep(by: 1))
        session.current = 4
        session.step(by: -1)
        #expect(session.current == 2)
    }

    @Test func markerCountsAsAnsweredWhenAllNumbersAre() {
        let unit = unit()
        let session = ExamSession(units: [unit])
        session.toggle("A", in: unit.groups[1])
        #expect(!session.isAnswered(unit.markers[2]))
        session.toggle("B", in: unit.groups[1])
        #expect(session.isAnswered(unit.markers[2]))
        #expect(session.answeredCount(in: unit) == 2)
    }

    @Test func movingAnOptionClearsItsOldSlot() throws {
        let unit = unit()
        let session = ExamSession(units: [unit])
        #expect(session.place(OptionPayload(groupID: "g1", label: "A"), at: 1, in: unit.groups[0], reusable: true))
        let payload = try #require(OptionPayload(OptionPayload(groupID: "g1", label: "A", source: 1).encoded))
        #expect(session.place(payload, at: 2, in: unit.groups[0], reusable: true))
        #expect(session.responses == [2: "A"])
        #expect(!session.place(payload, at: 3, in: unit.groups[1], reusable: true), "options stay in their own group")
    }

    @Test(arguments: [(3600.0, "60 minutes remaining"), (3541, "60 minutes remaining"), (60, "1 minute remaining"), (0, "Time is up"), (-5, "Time is up")])
    func remainingTimeRoundsUp(remaining: TimeInterval, expected: String) {
        #expect(ExamClock.text(remaining: remaining, elapsed: 0) == expected)
    }

    @Test func alertsAtTenAndFiveMinutes() {
        #expect(ExamClock.text(remaining: nil, elapsed: 725) == "12 minutes elapsed")
        #expect([601, 600, 590, 589, 300, 289].map { ExamClock.isAlerting(remaining: $0) } == [false, true, true, false, true, false])
        #expect(!ExamClock.isAlerting(remaining: nil))
    }
}

@Suite struct TextContentTests {
    private let content = TextContent([.text("The road was ", []), .blank(3), .text(" by ", [.bold]), .lineBreak, .text("the council.", [.italic, .underline])])

    @Test func blanksTakeOneCharacter() {
        #expect(content.text == "The road was \u{FFFC} by \nthe council.")
        #expect(content.blanks == [.init(number: 3, location: 13)])
        #expect(content.length == 31)
    }

    @Test func runsKeepTheirPositions() {
        #expect(content.runs == [
            .init(range: NSRange(location: 14, length: 4), style: .bold),
            .init(range: NSRange(location: 19, length: 12), style: [.italic, .underline]),
        ])
    }

    @Test func quotesShowBlanksAndStayInBounds() {
        #expect(content.quote(NSRange(location: 4, length: 18)) == "road was ____ by  the")
        #expect(content.quote(NSRange(location: 23, length: 500)) == "council.")
        #expect(TextContent("").quote(NSRange(location: 0, length: 5)).isEmpty)
    }
}
