import Foundation
import IELTSPackKit

/// 拼写练习的队列：答错的词排到队尾，直到拼对为止。
nonisolated struct SpellingDrill {
    struct Entry: Identifiable, Equatable {
        let unitID: String
        let item: SpellingSet.Item
        var id: String { item.id }
    }

    enum Feedback: Equatable {
        case correct
        case wrong(typed: String)
    }

    let total: Int
    private(set) var queue: [Entry]
    private(set) var feedback: Feedback?
    private(set) var missed: Set<String> = []

    var current: Entry? { queue.first }
    var finishedCount: Int { total - queue.count + (feedback == .correct ? 1 : 0) }
    var firstTryCount: Int { total - missed.count }

    init(_ entries: [Entry]) {
        queue = entries
        total = entries.count
    }

    /// 返回本次是否正确；已有结果时忽略。
    mutating func check(_ answer: String) -> Bool? {
        guard feedback == nil, let current else { return nil }
        let isCorrect = AnswerMatcher.matches(answer, accepted: current.item.answers)
        feedback = isCorrect ? .correct : .wrong(typed: answer)
        if !isCorrect { missed.insert(current.id) }
        return isCorrect
    }

    mutating func advance() {
        guard let feedback, !queue.isEmpty else { return }
        let entry = queue.removeFirst()
        if feedback != .correct { queue.append(entry) }
        self.feedback = nil
    }
}
