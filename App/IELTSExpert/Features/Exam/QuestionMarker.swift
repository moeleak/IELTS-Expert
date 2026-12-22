import Foundation
import IELTSPackKit

/// 机考题号导航中的一格。多选题的几个题号合为一格，如 “18–19”。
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

    /// 机考的选项不带字母，只有题目要求按字母作答时才显示。
    var showsOptionLetters: Bool {
        let text = instructions.reduce(into: "") { if case .text(let text, _) = $1 { $0 += text } }
        if text.localizedCaseInsensitiveContains("letter") { return true }
        // “the correct person, A–D”。段落标题题的 “paragraphs, A–G” 指的是段落。
        return kind != .headings && text.contains(/\b[A-Z]\s?[–-]\s?[A-Z]\b/)
    }
}

nonisolated extension ExamUnit {
    var markers: [QuestionMarker] { groups.flatMap(\.markers) }
}

/// 机考顶栏的计时文字，精确到分钟。
nonisolated enum ExamClock {
    static func text(remaining: TimeInterval?, elapsed: TimeInterval) -> String {
        guard let remaining else { return minutes(Int(elapsed / 60)) + " elapsed" }
        return remaining <= 0 ? "Time is up" : minutes(Int((remaining / 60).rounded(.up))) + " remaining"
    }

    /// 剩余 10 分钟和 5 分钟时各提醒十秒。
    static func isAlerting(remaining: TimeInterval?) -> Bool {
        guard let remaining else { return false }
        return (590...600).contains(remaining) || (290...300).contains(remaining)
    }

    private static func minutes(_ count: Int) -> String { count == 1 ? "1 minute" : "\(count) minutes" }
}
