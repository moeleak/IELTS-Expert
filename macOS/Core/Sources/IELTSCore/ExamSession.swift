import Foundation
import Observation

/// The answers of an attempt or review, and the question on the screen. A practice has one unit, a mock exam three or four; question numbers are unique across the exam.
@Observable
public final class ExamSession: Synced {
    @ObservationIgnored public let core: CoreExamSession
    @ObservationIgnored public let units: [ExamUnit]
    @ObservationIgnored public let isMock: Bool
    @ObservationIgnored public let numbers: [Int]

    public private(set) var responses: [Int: String] = [:]
    public private(set) var flagged: Set<Int> = []
    public private(set) var answeredCount = 0
    public private(set) var elapsed: TimeInterval = 0
    /// Nil when there is no limit.
    public private(set) var remaining: TimeInterval?
    /// Set after submitting, when the screen switches to review.
    public private(set) var grade: UnitGrade?
    public private(set) var unitIndex = 0
    /// Changes on every request to scroll to and focus a question, also to the same one.
    public private(set) var focusRequest = FocusRequest(number: nil, serial: 0)
    /// The sentences to highlight in the text during review.
    public private(set) var evidence: EvidenceRequest?
    private var shownCurrent: Int?
    private var shownPicked: OptionPayload?

    @ObservationIgnored private let group: SyncGroup
    @ObservationIgnored private var revision: UInt64?
    // They never change, so they are fetched once.
    @ObservationIgnored private let questions: [Int: Question]
    @ObservationIgnored private let markerLists: [String: [QuestionMarker]]
    @ObservationIgnored private let gaps: [String: [HeadingGap]]
    @ObservationIgnored private let paragraphLists: [String: [ParagraphContent]]
    @ObservationIgnored private let groupsInPassage: Set<String>
    @ObservationIgnored private let groupsWithLetters: Set<String>

    init(_ core: CoreExamSession, group: SyncGroup) {
        self.core = core
        self.group = group
        let units = core.units()
        self.units = units
        isMock = core.isMock()
        numbers = core.numbers()
        let groups = units.flatMap(\.groups)
        questions = Dictionary(groups.flatMap(\.questions).map { ($0.number, $0) }) { first, _ in first }
        markerLists = Dictionary(units.enumerated().map { ($1.id, core.markers(unitIndex: $0)) }) { first, _ in first }
        gaps = Dictionary(units.enumerated().map { ($1.id, core.headingGaps(unitIndex: $0)) }) { first, _ in first }
        paragraphLists = Dictionary(units.map { ($0.id, ($0.passage?.paragraphs ?? []).map(paragraphContent)) }) { first, _ in first }
        groupsInPassage = Set(groups.map(\.id).filter(core.isInPassage))
        groupsWithLetters = Set(groups.map(\.id).filter(core.showsOptionLetters))
        sync()
    }

    // MARK: The exam

    public var subject: Subject { units[0].subject }
    public var unit: ExamUnit { units[unitIndex] }
    public var isReview: Bool { grade != nil }

    public func question(_ number: Int) -> Question? { questions[number] }
    /// The cells of the navigation in the exam style.
    public func markers(in unit: ExamUnit) -> [QuestionMarker] { markerLists[unit.id] ?? [] }
    public func marker(of number: Int) -> QuestionMarker? { markerLists.values.joined().first { $0.numbers.contains(number) } }
    /// The text of each paragraph of the passage, and where its sentences are.
    public func paragraphs(in unit: ExamUnit) -> [ParagraphContent] { paragraphLists[unit.id] ?? [] }
    /// The gap of a heading question sits right above its paragraph.
    public func headingGap(above paragraph: Int, in unit: ExamUnit) -> HeadingGap? { gaps[unit.id]?.first { $0.paragraph == paragraph } }
    /// Whether all gaps of a group are in the passage, so that it has none below its instructions.
    public func isInPassage(_ group: QuestionGroup) -> Bool { groupsInPassage.contains(group.id) }
    /// The exam doesn't show option letters unless the question asks for a letter.
    public func showsOptionLetters(_ group: QuestionGroup) -> Bool { groupsWithLetters.contains(group.id) }

    // MARK: Answering

    /// The current question; determines the selected number and what the explanation panel shows.
    public var current: Int? {
        get { shownCurrent }
        set { group.change { core.setCurrent(number: newValue) } }
    }

    /// In the exam style, the option that was clicked and waits to be placed in a gap.
    public var picked: OptionPayload? {
        get { shownPicked }
        set { group.change { core.setPicked(option: newValue) } }
    }

    public func respond(_ number: Int, _ answer: String?) { group.change { core.respond(number: number, answer: answer) } }

    /// For the text fields of blanks, which may report their text again when they lose the cursor.
    public func type(_ text: String, in number: Int, hasCursor: Bool) { group.change { core.typeText(text: text, number: number, hasCursor: hasCursor) } }

    /// Puts an option into a gap. If it can be used only once, the gap that held it is cleared.
    public func place(_ label: String, at number: Int) { group.change { core.place(label: label, number: number) } }

    /// Places a dragged or picked option. Returns false when it belongs to another group.
    @discardableResult
    public func place(_ payload: OptionPayload, at number: Int) -> Bool { group.change { core.placeOption(payload: payload, number: number) } }

    /// A click on a gap in the exam style: puts the picked option down, or picks up the one in the gap.
    public func tapGap(_ number: Int) { group.change { core.tapGap(number: number) } }

    /// A click on an option of the bank in the exam style.
    public func tapOption(_ label: String, in group: QuestionGroup) { self.group.change { core.tapOption(label: label, groupId: group.id) } }

    /// Whether the option waits for a click on a gap.
    public func isPicked(_ label: String, in group: QuestionGroup) -> Bool {
        _ = shownPicked
        return core.isPicked(label: label, groupId: group.id)
    }

    /// Dragging an option back to the bank clears its gap.
    public func returnOption(_ payload: OptionPayload, to group: QuestionGroup) { self.group.change { core.returnOption(payload: payload, groupId: group.id) } }

    /// Single choice. `canClear`: another click on the chosen option takes the answer back.
    public func choose(_ label: String, for number: Int, canClear: Bool) { group.change { core.choose(number: number, label: label, canClear: canClear) } }

    /// Multiple choice: clears a chosen option; does nothing once the maximum is chosen.
    public func toggle(_ label: String, in group: QuestionGroup) { self.group.change { core.toggle(label: label, groupId: group.id) } }

    public func canToggle(_ label: String, in group: QuestionGroup) -> Bool {
        _ = (responses, grade)
        return core.canToggle(label: label, groupId: group.id)
    }

    public func chosenLabels(in group: QuestionGroup) -> Set<String> {
        _ = responses
        return Set(core.chosenLabels(groupId: group.id))
    }

    /// How a review marks an option of a question.
    public func mark(_ label: String, for number: Int) -> OptionMark {
        _ = (responses, grade)
        return core.mark(label: label, number: number)
    }

    public func toggleFlag(_ number: Int) { group.change { core.toggleFlag(number: number) } }

    public func isAnswered(_ number: Int) -> Bool {
        _ = responses
        return core.isAnswered(number: number)
    }

    public func isAnswered(_ marker: QuestionMarker) -> Bool {
        _ = responses
        return core.isMarkerAnswered(marker: marker)
    }

    public func answeredCount(in unit: ExamUnit) -> Int {
        _ = responses
        return units.firstIndex { $0.id == unit.id }.map(core.answeredCountIn) ?? 0
    }

    // MARK: Navigation

    public func go(to number: Int) { group.change { core.goTo(number: number) } }
    public func show(unit index: Int) { group.change { core.showUnit(index: index) } }
    public func move(by offset: Int) { group.change { core.moveBy(offset: offset) } }
    public func move(by offset: Int, from number: Int) { group.change { core.moveFrom(number: number, offset: offset) } }

    /// The arrows of the exam style move between the cells of the navigation, so a multiple-choice question is one step.
    public func step(by offset: Int) { group.change { core.step(offset: offset) } }

    public func canStep(by offset: Int) -> Bool {
        _ = shownCurrent
        return core.canStep(offset: offset)
    }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.responses, to: state.responses)
        update(\.flagged, to: Set(state.flagged))
        update(\.answeredCount, to: state.answeredCount)
        update(\.elapsed, to: state.elapsed)
        update(\.remaining, to: state.remaining)
        update(\.grade, to: state.grade)
        update(\.unitIndex, to: state.unitIndex)
        update(\.shownCurrent, to: state.current)
        update(\.shownPicked, to: state.picked)
        update(\.focusRequest, to: state.focusRequest)
        update(\.evidence, to: state.evidence)
    }
}
