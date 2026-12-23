import IELTSPackKit
import SwiftUI

/// The transcript shown when reviewing listening, with the time at which each sentence starts. Click a sentence to play it.
struct TranscriptPane: View {
    @Environment(ExamSession.self) private var session
    @State private var playing: Int?
    let run: ExamRun
    let transcript: Transcript

    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 4) {
                    ForEach(transcript.sentences) { sentence in
                        SentenceRow(run: run, sentence: sentence, isEvidence: session.evidence?.range.contains(sentence.index) ?? false, isPlaying: playing == sentence.index)
                            .id(sentence.index)
                    }
                }
                .padding(20)
            }
            .task(id: session.evidence) {
                guard let evidence = session.evidence else { return }
                withAnimation { proxy.scrollTo(evidence.range.lowerBound, anchor: .center) }
            }
        }
        .background { if let audio = run.audio { SentenceTracker(audio: audio, sentences: transcript.sentences, current: $playing) } }
        .background(.background)
        .accessibilityIdentifier("transcript")
    }
}

private struct SentenceRow: View {
    let run: ExamRun
    let sentence: Transcript.Sentence
    let isEvidence: Bool
    let isPlaying: Bool

    var body: some View {
        Button { if let audio = run.audio { run.play(sentence, on: audio) } } label: {
            HStack(alignment: .firstTextBaseline, spacing: 12) {
                Text((Double(sentence.start) / 1000).clock)
                    .font(.caption.monospacedDigit())
                    .foregroundStyle(isPlaying ? AnyShapeStyle(.tint) : AnyShapeStyle(.secondary))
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
