import Foundation
import IELTSPackKit
import Observation

/// The state of an attempt or review. A practice has one unit, a mock exam three or four; question numbers are unique across the exam.
@Observable
final class ExamSession {
    let units: [ExamUnit]
    let isMock: Bool
    /// The limit of a listening mock exam is known only after its audio is loaded.
    var timeLimit: TimeInterval?

    private(set) var responses: [Int: String]
    private(set) var flagged: Set<Int>
    private(set) var elapsed: TimeInterval
    /// Set after submitting, when the screen switches to review.
    private(set) var grade: UnitGrade?

    private(set) var unitIndex = 0
    /// The current question; determines the selected number and what the explanation panel shows.
    var current: Int?
    /// In the exam style, the option that was clicked and waits to be placed in a gap.
    var picked: OptionPayload?
    /// Incremented on every request to scroll to and focus a question, so that the same question can be requested again.
    private(set) var focusRequest = FocusRequest(number: nil, serial: 0)
    /// The sentences to highlight in the text during review.
    private(set) var evidence: EvidenceRequest?

    struct FocusRequest: Equatable {
        var number: Int?
        var serial: Int
    }

    struct EvidenceRequest: Equatable {
        var range: ClosedRange<Int>
        var serial: Int
    }

    init(units: [ExamUnit], isMock: Bool = false, timeLimit: TimeInterval? = nil, responses: [Int: String] = [:], flagged: Set<Int> = [], elapsed: TimeInterval = 0, isSubmitted: Bool = false) {
        self.units = units
        self.isMock = isMock
        self.timeLimit = timeLimit
        self.responses = responses
        self.flagged = flagged
        self.elapsed = elapsed
        if isSubmitted { grade = Grader.grade(units.flatMap(\.groups), responses: responses) }
        current = units.first?.questions.first?.number
    }

    var subject: Subject { units[0].subject }
    var unit: ExamUnit { units[unitIndex] }
    var isReview: Bool { grade != nil }
    var numbers: [Int] { units.flatMap { $0.questions.map(\.number) } }
    var answeredCount: Int { numbers.count { responses[$0]?.isEmpty == false } }
    var remaining: TimeInterval? { timeLimit.map { max(0, $0 - elapsed) } }

    func question(_ number: Int) -> Question? { units.lazy.flatMap(\.questions).first { $0.number == number } }

    // MARK: Answering

    func respond(_ number: Int, _ answer: String?) {
        guard !isReview else { return }
        current = number
        store(answer, for: number)
    }

    /// For the text fields of blanks.
    ///
    /// SwiftUI writes the text again whenever a field gains or loses the cursor, for the previous field even after the next one has become current.
    /// So ignore text that didn't change, and leave the current question alone when the cursor is elsewhere.
    func type(_ text: String, in number: Int, hasCursor: Bool) {
        guard !isReview, text != responses[number] ?? "" else { return }
        if hasCursor { current = number }
        store(text, for: number)
    }

    private func store(_ answer: String?, for number: Int) {
        if let answer, !answer.isEmpty { responses[number] = answer } else { responses[number] = nil }
    }

    /// Puts an option into a gap. If it can be used only once, the gap that held it is cleared.
    func place(_ label: String, at number: Int, in group: QuestionGroup, reusable: Bool) {
        guard !isReview else { return }
        if !reusable {
            for question in group.questions where question.number != number && responses[question.number] == label { responses[question.number] = nil }
        }
        respond(number, label)
    }

    /// Places a dragged or picked option; when it comes from another gap, that gap is cleared.
    func place(_ payload: OptionPayload, at number: Int, in group: QuestionGroup, reusable: Bool) -> Bool {
        guard !isReview, payload.groupID == group.id else { return false }
        if let source = payload.source, source != number { responses[source] = nil }
        place(payload.label, at: number, in: group, reusable: reusable)
        picked = nil
        return true
    }

    func chosenLabels(in group: QuestionGroup) -> Set<String> { Set(group.questions.compactMap { responses[$0.number] }) }

    /// Multiple choice: clears a chosen option; does nothing once the maximum is chosen.
    func toggle(_ label: String, in group: QuestionGroup) {
        guard !isReview else { return }
        if let chosen = group.questions.first(where: { responses[$0.number] == label }) {
            respond(chosen.number, nil)
        } else if let empty = group.questions.first(where: { responses[$0.number] == nil }) {
            respond(empty.number, label)
        }
    }

    func toggleFlag(_ number: Int) {
        guard !isReview else { return }
        flagged.formSymmetricDifference([number])
    }

    // MARK: Navigation

    func go(to number: Int) {
        guard let index = units.firstIndex(where: { $0.questions.contains { $0.number == number } }) else { return }
        unitIndex = index
        current = number
        focusRequest = FocusRequest(number: number, serial: focusRequest.serial + 1)
    }

    func show(unit index: Int) {
        guard units.indices.contains(index), index != unitIndex else { return }
        unitIndex = index
        current = units[index].questions.first?.number
        picked = nil
        evidence = nil
    }

    func move(by offset: Int) {
        if let current { move(by: offset, from: current) }
    }

    func move(by offset: Int, from number: Int) {
        let numbers = numbers
        guard let index = numbers.firstIndex(of: number), numbers.indices.contains(index + offset) else { return }
        go(to: numbers[index + offset])
    }

    /// The arrows of the exam style move between the cells of the navigation, so a multiple-choice question is one step.
    func step(by offset: Int) {
        if let target = marker(at: offset) { go(to: target.id) }
    }

    func canStep(by offset: Int) -> Bool { marker(at: offset) != nil }

    private func marker(at offset: Int) -> QuestionMarker? {
        let markers = units.flatMap(\.markers)
        guard let current, let index = markers.firstIndex(where: { $0.numbers.contains(current) }), markers.indices.contains(index + offset) else { return nil }
        return markers[index + offset]
    }

    func isAnswered(_ marker: QuestionMarker) -> Bool { marker.numbers.allSatisfy { responses[$0]?.isEmpty == false } }

    func answeredCount(in unit: ExamUnit) -> Int { unit.questions.count { responses[$0.number]?.isEmpty == false } }

    func locate(_ question: Question) {
        guard let range = question.evidenceRange else { return }
        evidence = EvidenceRequest(range: range, serial: (evidence?.serial ?? 0) + 1)
    }

    // MARK: Timing and submission

    /// Returns true when time is up.
    func advance(by seconds: TimeInterval) -> Bool {
        guard !isReview else { return false }
        elapsed += seconds
        return remaining == 0
    }

    @discardableResult
    func submit() -> UnitGrade {
        if let grade { return grade }
        let result = Grader.grade(units.flatMap(\.groups), responses: responses)
        grade = result
        return result
    }
}
