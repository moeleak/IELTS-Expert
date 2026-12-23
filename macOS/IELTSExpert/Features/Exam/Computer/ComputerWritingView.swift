import IELTSPackKit
import SwiftUI

/// The exam-style screen for writing.
struct ComputerWritingView: View {
    @State private var isSubmitting = false
    @Bindable var run: WritingRun
    let onExit: () -> Void

    var body: some View {
        ComputerShell(
            isSubmitting: $isSubmitting,
            notesPanel: NotesPanel(sources: run.tasks.map { .init(unitID: $0.id, part: $0.task) }, packID: run.packID),
            summary: run.tasks.indices.map { "Part \(run.tasks[$0].task): \(WordCounter.count(run.texts[$0])) words." }.joined(separator: " "),
            previous: run.index > 0 ? { run.index -= 1 } : nil,
            next: run.index + 1 < run.tasks.count ? { run.index += 1 } : nil,
            onExit: onExit, onSubmit: { run.submit() }
        ) {
            ExamTimeLabel(remaining: run.remaining, elapsed: run.elapsed)
        } accessory: {
            EmptyView()
        } content: {
            VStack(spacing: 0) {
                ExamBanner(part: run.task.task, text: AttributedString("You should spend about \(run.task.minutes) minutes on this task. Write at least \(run.task.minimumWords) words.")).padding(16)
                ExamSplit {
                    WritingPrompt(task: run.task).annotatable(unitID: run.task.id, packID: run.packID).id(run.index)
                } trailing: {
                    WritingEditor(text: $run.texts[run.index], wordCount: run.wordCount).id(run.index)
                }
            }
        } navigation: {
            WritingNavigation(run: run, isSubmitting: $isSubmitting)
        }
    }
}

private struct WritingPrompt: View {
    let task: WritingTask

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 24) {
                ForEach(Array(task.prompt.enumerated()), id: \.offset) { AnnotatedText($0.element, anchor: "prompt/\($0.offset)", style: TextStyle(isBold: true)) }
                if let image = task.image { PackImage(path: image, isZoomable: false).id(image) }
            }
            .padding(.leading, 16)
            .padding(.trailing, 32)
            .padding(.vertical, 24)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}

private struct WritingEditor: View {
    @Environment(\.examTheme) private var theme
    @FocusState private var isFocused: Bool
    @Binding var text: String
    let wordCount: Int

    var body: some View {
        if let theme {
            VStack(alignment: .trailing, spacing: 10) {
                TextEditor(text: $text)
                    .font(theme.font())
                    .foregroundStyle(theme[\.text])
                    .lineSpacing(theme.lineSpacing)
                    .scrollContentBackground(.hidden)
                    .autocorrectionDisabled()
                    .focused($isFocused)
                    .padding(8)
                    .background(theme[\.background])
                    .overlay { RoundedRectangle(cornerRadius: 3).strokeBorder(theme[isFocused ? \.essayFocused : \.essay]) }
                    .accessibilityIdentifier("essay")
                Text("Words: \(wordCount)").accessibilityIdentifier("word-count")
            }
            .padding(.top, 24)
            .padding(.leading, 32)
            .padding(.trailing, 32)
            // Leave room for the arrows in the bottom-right corner.
            .padding(.bottom, 104)
        }
    }
}

private struct WritingNavigation: View {
    @Environment(\.examTheme) private var theme
    let run: WritingRun
    @Binding var isSubmitting: Bool

    var body: some View {
        if let theme {
            HStack(spacing: 0) {
                ForEach(run.tasks.indices, id: \.self) { index in
                    let isActive = index == run.index && !isSubmitting
                    let isAttempted = WordCounter.count(run.texts[index]) > 0
                    Button {
                        run.index = index
                        isSubmitting = false
                    } label: {
                        HStack(spacing: 14) {
                            Text("Part \(run.tasks[index].task)").fontWeight(isActive ? .semibold : .regular)
                            if !isActive { Text("\(isAttempted ? 1 : 0) of 1").foregroundStyle(theme[\.faint]) }
                        }
                        .padding(.horizontal, 20)
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: isActive ? .leading : .center)
                        .overlay(alignment: .top) { if isActive { (isAttempted ? theme[\.answered] : theme[\.track]).frame(height: 3) } }
                        .contentShape(.rect)
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("part-\(index + 1)")
                }
            }
            .foregroundStyle(theme[\.navigation])
        }
    }
}
