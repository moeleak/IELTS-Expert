import Foundation
import IELTSPackKit
import Observation

/// 一次作答或复盘的状态。一套练习有一个单元，模考有三到四个；题号在整场考试中唯一。
@Observable
final class ExamSession {
    let units: [ExamUnit]
    let isMock: Bool
    /// 听力模考的时限要等音频载入后才知道。
    var timeLimit: TimeInterval?

    private(set) var responses: [Int: String]
    private(set) var flagged: Set<Int>
    private(set) var elapsed: TimeInterval
    /// 交卷后才有值，此时界面进入复盘状态。
    private(set) var grade: UnitGrade?

    private(set) var unitIndex = 0
    /// 当前题号，决定题号条的选中项和复盘面板的内容。
    var current: Int?
    /// 每次请求滚动并聚焦到某题时递增，同一题也能重复触发。
    private(set) var focusRequest = FocusRequest(number: nil, serial: 0)
    /// 复盘时要在原文中高亮的句子。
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

    // MARK: 作答

    func respond(_ number: Int, _ answer: String?) {
        guard !isReview else { return }
        current = number
        if let answer, !answer.isEmpty { responses[number] = answer } else { responses[number] = nil }
    }

    /// 把选项放进空位。不可重复使用时，原先占用它的空位会被清空。
    func place(_ label: String, at number: Int, in group: QuestionGroup, reusable: Bool) {
        guard !isReview else { return }
        if !reusable {
            for question in group.questions where question.number != number && responses[question.number] == label { responses[question.number] = nil }
        }
        respond(number, label)
    }

    func chosenLabels(in group: QuestionGroup) -> Set<String> { Set(group.questions.compactMap { responses[$0.number] }) }

    /// 多选题：已选则取消；选满后再点不生效。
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

    // MARK: 导航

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
        evidence = nil
    }

    func move(by offset: Int) {
        let numbers = numbers
        guard let current, let index = numbers.firstIndex(of: current), numbers.indices.contains(index + offset) else { return }
        go(to: numbers[index + offset])
    }

    func locate(_ question: Question) {
        guard let range = question.evidenceRange else { return }
        evidence = EvidenceRequest(range: range, serial: (evidence?.serial ?? 0) + 1)
    }

    // MARK: 计时与交卷

    /// 返回 true 表示时间已到。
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
