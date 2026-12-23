import Foundation
import IELTSPackKit

/// Assembles a paper with the structure of the real exam.
nonisolated enum MockPaper {
    static func parts(of subject: Subject) -> ClosedRange<Int> {
        switch subject {
        case .listening: 1...4
        case .reading: 1...3
        case .writing: 1...2
        }
    }

    /// Reading and writing take 60 minutes each; listening depends on the audio, plus 2 minutes to check answers.
    static let minutes = 60
    static let listeningReview: TimeInterval = 120

    /// Draws one unit at random for each part, preferring ones that haven't been done.
    static func random(
        _ subject: Subject, exams: [ExamSummary], attempted: Set<String>, using generator: inout some RandomNumberGenerator
    ) -> [String]? {
        pick(parts(of: subject), attempted: attempted, using: &generator) { part in
            exams.filter { $0.subject == subject && $0.part == part }.map(\.id)
        }
    }

    static func random(writing: [WritingSummary], attempted: Set<String>, using generator: inout some RandomNumberGenerator) -> [String]? {
        pick(parts(of: .writing), attempted: attempted, using: &generator) { task in writing.filter { $0.task == task }.map(\.id) }
    }

    private static func pick(
        _ parts: ClosedRange<Int>, attempted: Set<String>, using generator: inout some RandomNumberGenerator, candidates: (Int) -> [String]
    ) -> [String]? {
        var chosen: [String] = []
        for part in parts {
            let all = candidates(part)
            let fresh = all.filter { !attempted.contains($0) }
            guard let id = (fresh.isEmpty ? all : fresh).randomElement(using: &generator) else { return nil }
            chosen.append(id)
        }
        return chosen
    }
}
