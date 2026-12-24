import IELTSCore
import SwiftUI

struct SpellingScreen: View {
    @Environment(Navigator.self) private var navigator
    @Environment(LibraryModel.self) private var library
    @FocusState private var isFocused: Bool
    @State var run: SpellingRun

    var body: some View {
        VStack(spacing: 0) {
            ProgressView(value: Double(run.finishedCount), total: Double(max(run.total, 1)))
                .padding(.horizontal, 24).padding(.top, 16)
                .accessibilityLabel("Progress")
            Group {
                if let item = run.current { card(item) } else { summary }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(.background)
        .navigationTitle(run.title)
        .navigationSubtitle("\(run.finishedCount) / \(run.total)")
        .toolbar {
            ToolbarItem(placement: .navigation) {
                Button("Back", systemImage: "chevron.left") { navigator.close() }.accessibilityIdentifier("close-activity")
            }
        }
        // The online pack fetches the audio of the whole set first, so that moving on doesn't have to wait.
        .task { try? await library.prepare(run.audioPaths) }
        .ending(run)
    }

    private let plain = InlineStyle(bold: false, italic: false, underline: false)

    private func card(_ item: SpellingItem) -> some View {
        VStack(spacing: 24) {
            HStack(spacing: 12) {
                Button("Play Sentence", systemImage: "speaker.wave.2") { Task { await run.play(item.sentenceAudio) } }
                    .keyboardShortcut("r")
                    .disabled(item.sentenceAudio == nil)
                Button("Play Word", systemImage: "textformat.abc") { Task { await run.play(item.wordAudio) } }
                    .keyboardShortcut("r", modifiers: [.command, .shift])
                    .disabled(item.wordAudio == nil)
            }
            InlineFlow(inlines: [.text(value: item.prefix, style: plain), .blank(number: 0), .text(value: item.suffix, style: plain)], centered: true) { _ in field }
                .font(.title2)
            if let translation = item.translation { Text(translation).foregroundStyle(.secondary).multilineTextAlignment(.center) }
            feedback(item)
            if let error = run.audioError { Text(error).font(.caption).foregroundStyle(.red) }
        }
        .padding(32)
        .frame(maxWidth: 680)
        .task(id: item.id) {
            isFocused = true
            await run.play(item.sentenceAudio)
        }
    }

    private var field: some View {
        TextField("", text: $run.input)
            .textFieldStyle(.plain)
            .multilineTextAlignment(.center)
            .autocorrectionDisabled()
            .focused($isFocused)
            .frame(width: 220)
            .padding(.vertical, 4)
            .overlay(alignment: .bottom) { Rectangle().frame(height: 2).foregroundStyle(underline) }
            .onSubmit {
                run.confirm()
                isFocused = true
            }
            .accessibilityLabel("Type the word")
            .accessibilityIdentifier("spelling-field")
    }

    private var underline: Color {
        switch run.feedback {
        case nil: .accentColor
        case true?: .green
        case false?: .red
        }
    }

    @ViewBuilder
    private func feedback(_ item: SpellingItem) -> some View {
        VStack(spacing: 12) {
            switch run.feedback {
            case nil:
                HStack {
                    Button("Show Answer") { run.reveal() }
                    Button("Check") { run.confirm() }.buttonStyle(.borderedProminent)
                }
            case true?:
                Label("Correct", systemImage: "checkmark.circle.fill").foregroundStyle(.green).font(.title3)
                meaning(item)
                Button("Continue") { run.confirm() }.buttonStyle(.borderedProminent)
            case false?:
                Text(item.answers.joined(separator: " / ")).font(.title2.bold()).foregroundStyle(.green).textSelection(.enabled)
                meaning(item)
                Text("It will come up again later").font(.caption).foregroundStyle(.secondary)
                Button("Continue") { run.confirm() }.buttonStyle(.borderedProminent)
            }
        }
        .frame(minHeight: 140, alignment: .top)
    }

    @ViewBuilder
    private func meaning(_ item: SpellingItem) -> some View {
        if let meaning = item.meaning { Text(meaning).foregroundStyle(.secondary) }
    }

    private var summary: some View {
        ContentUnavailableView {
            Label(run.total == 0 ? "No Words to Practise" : "All Words Spelled Correctly", systemImage: "checkmark.seal")
        } description: {
            if run.total > 0 { Text("\(run.total) words, \(run.firstTryCount) right the first time.") }
        } actions: {
            Button("Back") { navigator.close() }.buttonStyle(.borderedProminent)
        }
    }
}
