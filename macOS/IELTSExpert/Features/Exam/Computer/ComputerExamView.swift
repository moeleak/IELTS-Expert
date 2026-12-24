import IELTSCore
import SwiftUI

/// The exam-style screen for listening and reading.
struct ComputerExamView: View {
    @State private var isSubmitting = false
    let run: ExamRun
    /// Listening doesn't start the clock or the audio until Play is clicked.
    let isWaiting: Bool
    let onStart: () -> Void
    let onExit: () -> Void

    private var session: ExamSession { run.session }

    var body: some View {
        ComputerShell(
            isSubmitting: $isSubmitting,
            notes: run.notes,
            summary: "You have answered \(session.answeredCount) of \(session.numbers.count) questions.",
            previous: session.canStep(by: -1) ? { session.step(by: -1) } : nil,
            next: session.canStep(by: 1) ? { session.step(by: 1) } : nil,
            onExit: onExit, onSubmit: { run.submit() }
        ) {
            ExamStatus(run: run)
        } accessory: {
            // The real exam has no playback controls; these only appear in practice.
            if let audio = run.audio, !run.isLiveMock { AudioBar(audio: audio).font(.body).frame(maxWidth: 520) }
        } content: {
            questions.annotatable(unitID: session.unit.id)
        } navigation: {
            PartNavigation(session: session, isSubmitting: $isSubmitting)
        }
        .disabled(isWaiting)
        .overlay { if isWaiting { ListeningStart(run: run, onStart: onStart, onExit: onExit) } }
    }

    @ViewBuilder
    private var questions: some View {
        let unit = session.unit
        if let passage = unit.passage {
            VStack(spacing: 0) {
                ExamBanner(part: unit.part, text: unit.instructions.attributed).padding(16)
                ExamSplit {
                    PassageView(unit: unit, passage: passage).id(unit.id)
                } trailing: {
                    QuestionsPane(unit: unit).id(unit.id)
                }
            }
        } else {
            QuestionsPane(unit: unit, showsBanner: true).id(unit.id)
        }
    }
}

private struct ExamStatus: View {
    let run: ExamRun

    var body: some View {
        if run.isListening {
            Label("Audio is Playing", systemImage: "speaker.wave.2.fill").accessibilityIdentifier("mock-audio")
        } else {
            ExamTimeLabel(remaining: run.session.remaining, elapsed: run.session.elapsed)
        }
    }
}

/// The notice shown before a listening test starts.
private struct ListeningStart: View {
    let run: ExamRun
    let onStart: () -> Void
    let onExit: () -> Void

    var body: some View {
        VStack(spacing: 20) {
            Image(systemName: "headphones").font(.system(size: 96, weight: .medium))
            Text("You will be listening to an audio clip during this test." + (run.session.isMock ? " You will not be permitted to pause or rewind the audio while answering the questions." : ""))
                .multilineTextAlignment(.center)
            Text("To continue, click Play.")
            if let error = run.audio?.error { Text(verbatim: "Can’t play the audio: \(error)").multilineTextAlignment(.center).accessibilityIdentifier("audio-failure") }
            Button(action: onStart) {
                Label { Text(verbatim: "Play") } icon: { Image(systemName: "play.circle.fill") }.padding(.horizontal, 22).frame(height: 46).background(.black, in: .rect(cornerRadius: 3)).contentShape(.rect)
            }
            .buttonStyle(.plain)
            .keyboardShortcut(.defaultAction)
            .accessibilityIdentifier("start-audio")
            Button("Exit", action: onExit).buttonStyle(.plain).opacity(0.8)
        }
        .font(.custom("Arial", fixedSize: 16))
        .foregroundStyle(.white)
        .padding(40)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(.black.opacity(0.72))
        .contentShape(.rect)
    }
}

/// Bottom navigation: the current part lists its question numbers, the others only show progress.
private struct PartNavigation: View {
    @Environment(\.examTheme) private var theme
    let session: ExamSession
    @Binding var isSubmitting: Bool

    var body: some View {
        // With large text or a narrow window, use a smaller font instead of truncating the numbers.
        ViewThatFits(in: .horizontal) {
            ForEach([1, 0.85, 0.72, 0.6], id: \.self) { row(ratio: $0) }
        }
    }

    @ViewBuilder
    private func row(ratio: CGFloat) -> some View {
        if let theme {
            HStack(spacing: 0) {
                ForEach(Array(session.units.enumerated()), id: \.element.id) { index, unit in
                    if index == session.unitIndex, !isSubmitting {
                        activePart(unit, ratio: ratio, theme: theme)
                    } else {
                        Button {
                            session.show(unit: index)
                            isSubmitting = false
                        } label: {
                            HStack(spacing: 14) {
                                Text("Part \(unit.part)")
                                Text("\(session.answeredCount(in: unit)) of \(unit.questions.count)").foregroundStyle(theme[\.faint])
                            }
                            .fixedSize()
                            .padding(.horizontal, 14)
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                            .contentShape(.rect)
                        }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("part-\(index + 1)")
                    }
                }
                if session.units.count == 1, !isSubmitting { Spacer(minLength: 0) }
            }
            .font(theme.font(ratio))
            .foregroundStyle(theme[\.navigation])
        }
    }

    private func activePart(_ unit: ExamUnit, ratio: CGFloat, theme: ExamTheme) -> some View {
        HStack(spacing: 0) {
            Text("Part \(unit.part)")
                .fontWeight(.semibold)
                .padding(.leading, 20)
                .padding(.trailing, 28)
                .frame(maxHeight: .infinity)
                .overlay(alignment: .top) { track(theme[\.track]) }
            ForEach(session.markers(in: unit)) { marker in
                let isCurrent = session.current.map(marker.numbers.contains) ?? false
                let isAnswered = session.isAnswered(marker)
                let isFlagged = marker.numbers.contains(where: session.flagged.contains)
                Button { session.go(to: marker.id) } label: {
                    Text(marker.label)
                        .fontWeight(isCurrent ? .bold : .regular)
                        .padding(.horizontal, 5)
                        .padding(.vertical, 4)
                        .overlay { RoundedRectangle(cornerRadius: 3).strokeBorder(isCurrent ? theme[\.accent] : .clear, lineWidth: 2) }
                        .overlay(alignment: .topTrailing) { if isFlagged { Circle().fill(.orange).frame(width: 7, height: 7).offset(x: 2, y: -2) } }
                        .frame(maxHeight: .infinity)
                        .overlay(alignment: .top) { track(isAnswered ? theme[\.answered] : theme[\.track]) }
                        .contentShape(.rect)
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Question \(marker.label)")
                .accessibilityValue(answerState(isAnswered: isAnswered, isFlagged: isFlagged))
                .accessibilityAddTraits(isCurrent ? .isSelected : [])
                .accessibilityIdentifier("number-\(marker.id)")
            }
        }
        .fixedSize(horizontal: true, vertical: false)
    }

    private func track(_ color: Color) -> some View { color.frame(height: 3).padding(.horizontal, 1) }
}
