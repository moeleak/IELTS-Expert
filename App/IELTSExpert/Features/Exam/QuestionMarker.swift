import Foundation
import IELTSPackKit

/// A cell of the exam-style navigation. The numbers of a multiple-choice question share one cell, such as "18–19".
nonisolated struct QuestionMarker: Identifiable, Equatable {
    let numbers: [Int]

    var id: Int { numbers[0] }
    var label: String { numbers.count == 1 ? "\(numbers[0])" : "\(numbers[0])–\(numbers[numbers.count - 1])" }
}

nonisolated extension QuestionGroup {
    var markers: [QuestionMarker] {
        if case .multiChoice = body { return [QuestionMarker(numbers: questions.map(\.number))] }
        return questions.map { QuestionMarker(numbers: [$0.number]) }
    }

    /// The exam doesn't show option letters unless the question asks for a letter.
    var showsOptionLetters: Bool {
        let text = instructions.reduce(into: "") { if case .text(let text, _) = $1 { $0 += text } }
        if text.localizedCaseInsensitiveContains("letter") { return true }
        // "the correct person, A–D". In heading questions, "paragraphs, A–G" refers to the paragraphs instead.
        return kind != .headings && text.contains(/\b[A-Z]\s?[–-]\s?[A-Z]\b/)
    }
}

nonisolated extension ExamUnit {
    var markers: [QuestionMarker] { groups.flatMap(\.markers) }
}

/// The time shown in the exam header, to the minute.
nonisolated enum ExamClock {
    static func text(remaining: TimeInterval?, elapsed: TimeInterval) -> String {
        guard let remaining else { return minutes(Int(elapsed / 60)) + " elapsed" }
        return remaining <= 0 ? "Time is up" : minutes(Int((remaining / 60).rounded(.up))) + " remaining"
    }

    /// Alerts for ten seconds when 10 and 5 minutes remain.
    static func isAlerting(remaining: TimeInterval?) -> Bool {
        guard let remaining else { return false }
        return (590...600).contains(remaining) || (290...300).contains(remaining)
    }

    private static func minutes(_ count: Int) -> String { count == 1 ? "1 minute" : "\(count) minutes" }
}
