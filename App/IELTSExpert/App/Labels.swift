import IELTSPackKit
import SwiftUI

extension Subject {
    var label: String {
        switch self {
        case .listening: String(localized: "Listening")
        case .reading: String(localized: "Reading")
        case .writing: String(localized: "Writing")
        }
    }

    var symbol: String {
        switch self {
        case .listening: "headphones"
        case .reading: "book"
        case .writing: "pencil.line"
        }
    }

    var partName: String { self == .reading ? "Passage" : "Part" }

    var mockTitle: String {
        switch self {
        case .listening: String(localized: "Listening Mock Exam")
        case .reading: String(localized: "Reading Mock Exam")
        case .writing: String(localized: "Writing Mock Exam")
        }
    }
}

/// How the state of a question is described to assistive technologies.
enum AnswerState {
    static func text(isAnswered: Bool, isFlagged: Bool) -> String {
        switch (isAnswered, isFlagged) {
        case (true, false): String(localized: "Answered")
        case (true, true): String(localized: "Answered, flagged")
        case (false, false): String(localized: "Unanswered")
        case (false, true): String(localized: "Unanswered, flagged")
        }
    }
}

extension QuestionKind {
    var label: String {
        switch self {
        case .completion: String(localized: "Completion")
        case .singleChoice: String(localized: "Multiple Choice")
        case .judgement: String(localized: "True/False/Not Given")
        case .multiChoice: String(localized: "Multiple Answers")
        case .matching: String(localized: "Matching")
        case .headings: String(localized: "Headings")
        case .labelling: String(localized: "Map Labelling")
        case .paragraphLocating: String(localized: "Paragraph Matching")
        }
    }
}

extension WritingTask.Category {
    var label: String {
        switch self {
        case .dataChart: String(localized: "Chart")
        case .map: String(localized: "Map")
        case .process: String(localized: "Process")
        case .diagram: String(localized: "Diagram")
        case .opinion: String(localized: "Opinion")
        case .discussion: String(localized: "Discussion")
        case .report: String(localized: "Problem and Solution")
        case .mixed: String(localized: "Mixed")
        case .comparison: String(localized: "Comparison")
        case .advantageDisadvantage: String(localized: "Advantages and Disadvantages")
        }
    }
}

extension Explanation.Kind {
    var label: String {
        switch self {
        case .analysis: String(localized: "Explanation")
        case .quote: String(localized: "Quote")
        case .trap: String(localized: "Distractor")
        }
    }

    var symbol: String {
        switch self {
        case .analysis: "lightbulb"
        case .quote: "quote.opening"
        case .trap: "exclamationmark.triangle"
        }
    }

    var tint: Color {
        switch self {
        case .analysis: .blue
        case .quote: .green
        case .trap: .orange
        }
    }
}

extension TimeInterval {
    /// Such as "9:05" or "1:02:30".
    var clock: String {
        let seconds = Int(self.rounded(.down))
        let (h, m, s) = (seconds / 3600, seconds / 60 % 60, seconds % 60)
        return h > 0 ? String(format: "%d:%02d:%02d", h, m, s) : String(format: "%d:%02d", m, s)
    }
}

extension View {
    /// Liquid Glass on macOS 26, a standard material on earlier systems.
    @ViewBuilder
    func floatingSurface(cornerRadius: CGFloat = 16) -> some View {
        if #available(macOS 26, *) {
            glassEffect(.regular, in: .rect(cornerRadius: cornerRadius))
        } else {
            background(.regularMaterial, in: .rect(cornerRadius: cornerRadius))
                .overlay { RoundedRectangle(cornerRadius: cornerRadius).strokeBorder(.separator) }
                .shadow(color: .black.opacity(0.08), radius: 8, y: 2)
        }
    }
}
