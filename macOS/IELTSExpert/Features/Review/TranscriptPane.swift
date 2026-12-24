import IELTSCore
import SwiftUI

/// The transcript shown when reviewing listening, with the time at which each sentence starts. Click a sentence to play it.
struct TranscriptPane: View {
    @Environment(ExamSession.self) private var session
    let run: ExamRun
    let transcript: Transcript

    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 4) {
                    ForEach(transcript.sentences) { sentence in
                        SentenceRow(run: run, sentence: sentence, isEvidence: isEvidence(sentence), isPlaying: run.currentSentence == sentence.index)
                            .id(sentence.index)
                    }
                }
                .padding(20)
            }
            .task(id: session.evidence) {
                guard let evidence = session.evidence else { return }
                withAnimation { proxy.scrollTo(evidence.first, anchor: .center) }
            }
        }
        .background(.background)
        .accessibilityIdentifier("transcript")
    }

    private func isEvidence(_ sentence: TranscriptSentence) -> Bool { session.evidence.map { $0.first <= sentence.index && sentence.index <= $0.last } ?? false }
}

private struct SentenceRow: View {
    let run: ExamRun
    let sentence: TranscriptSentence
    let isEvidence: Bool
    let isPlaying: Bool

    var body: some View {
        Button { run.play(sentence) } label: {
            HStack(alignment: .firstTextBaseline, spacing: 12) {
                Text((Double(sentence.start) / 1000).clock)
                    .font(.caption.monospacedDigit())
                    .foregroundStyle(.secondary)
                    .frame(minWidth: 32, alignment: .trailing)
                Text(sentence.text).frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 4)
            .background(isEvidence ? Color.green.opacity(0.22) : isPlaying ? Color.accentColor.opacity(0.14) : .clear, in: .rect(cornerRadius: 6))
            .contentShape(.rect)
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isEvidence ? .isSelected : [])
        .accessibilityIdentifier("sentence-\(sentence.index)")
    }
}
