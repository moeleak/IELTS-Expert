import IELTSPackKit
import SwiftUI

/// The explanations on the right during review.
struct ExplanationPanel: View {
    @Environment(ExamSession.self) private var session
    let run: ExamRun

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                if run.showsScore, let grade = session.grade { score(grade) }
                if let number = session.current, let question = session.question(number), session.isReview {
                    detail(question)
                } else {
                    ContentUnavailableView("Select a Question", systemImage: "text.magnifyingglass", description: Text("Click a question number to see its explanation."))
                }
            }
            .padding(16)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .accessibilityIdentifier("explanations")
    }

    private func score(_ grade: UnitGrade) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text("\(grade.correct) / \(grade.total)").font(.largeTitle.bold().monospacedDigit()).accessibilityIdentifier("score")
            Text("Time used: \(session.elapsed.clock)").foregroundStyle(.secondary)
            if let band = run.band {
                Text("Estimated band \(band.formatted(.number.precision(.fractionLength(1))))").font(.headline)
                Text("Estimated from a widely used public conversion table, for reference only.").font(.caption).foregroundStyle(.secondary)
            }
        }
    }

    @ViewBuilder
    private func detail(_ question: Question) -> some View {
        Divider()
        VStack(alignment: .leading, spacing: 8) {
            Text("Question \(question.number)").font(.headline)
            AnswerBadge(number: question.number)
            if question.evidenceRange != nil {
                Button("Find in Text", systemImage: "text.viewfinder") { run.locate(question) }
                    .accessibilityIdentifier("locate")
            }
        }
        if question.explanations.isEmpty { Text("There is no explanation for this question.").foregroundStyle(.secondary) }
        ForEach(Array(question.explanations.enumerated()), id: \.offset) { _, explanation in
            VStack(alignment: .leading, spacing: 4) {
                Label(explanation.kind.label, systemImage: explanation.kind.symbol).font(.caption.bold()).foregroundStyle(explanation.kind.tint)
                Text(explanation.text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
            }
            .padding(10)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(explanation.kind.tint.opacity(0.08), in: .rect(cornerRadius: 8))
        }
    }
}
