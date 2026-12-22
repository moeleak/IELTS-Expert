import Foundation

public struct UnitGrade: Hashable, Sendable {
    /// Question number → whether it is correct. Unanswered questions are false.
    public var results: [Int: Bool]
    public var correct: Int { results.values.count { $0 } }
    public var total: Int { results.count }

    public init(results: [Int: Bool]) { self.results = results }
}

public enum Grader {
    /// `responses` is keyed by question number. Each number of a multiple-choice question holds one chosen label, in any order.
    public static func grade(_ groups: [QuestionGroup], responses: [Int: String]) -> UnitGrade {
        var results: [Int: Bool] = [:]
        for group in groups {
            if case .multiChoice = group.body {
                let chosen = Set(group.questions.compactMap { responses[$0.number].map(AnswerMatcher.normalize) })
                for question in group.questions {
                    results[question.number] = question.answers.contains { chosen.contains(AnswerMatcher.normalize($0)) }
                }
            } else {
                for question in group.questions {
                    results[question.number] = AnswerMatcher.matches(responses[question.number] ?? "", accepted: question.answers)
                }
            }
        }
        return UnitGrade(results: results)
    }
}

/// Estimates the band from a raw score out of 40. The real conversion varies slightly between tests, so this is for reference only.
public enum BandScale {
    private static let listening: [(Int, Double)] = [
        (39, 9), (37, 8.5), (35, 8), (32, 7.5), (30, 7), (26, 6.5), (23, 6), (18, 5.5), (16, 5), (13, 4.5), (11, 4), (8, 3.5), (6, 3), (4, 2.5),
    ]
    private static let academicReading: [(Int, Double)] = [
        (39, 9), (37, 8.5), (35, 8), (33, 7.5), (30, 7), (27, 6.5), (23, 6), (19, 5.5), (15, 5), (13, 4.5), (10, 4), (8, 3.5), (6, 3), (4, 2.5),
    ]

    /// Only complete sets of 40 questions get an estimate.
    public static func estimate(_ subject: Subject, correct: Int, total: Int) -> Double? {
        guard total == 40, (0...40).contains(correct) else { return nil }
        let table: [(Int, Double)]
        switch subject {
        case .listening: table = listening
        case .reading: table = academicReading
        case .writing: return nil
        }
        return table.first { correct >= $0.0 }?.1 ?? (correct > 0 ? 2 : 0)
    }
}
