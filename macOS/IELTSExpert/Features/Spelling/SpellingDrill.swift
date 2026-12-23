import Foundation
import IELTSPackKit

/// The queue of a spelling drill: missed words go to the end until they are spelled correctly.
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

    /// Returns whether this answer is correct; ignored if there is already a result.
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
