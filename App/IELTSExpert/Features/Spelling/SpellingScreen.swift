import IELTSPackKit
import Observation
import SwiftUI

@Observable
final class SpellingRun {
    let title: String
    private(set) var drill: SpellingDrill
    private(set) var audioError: String?
    var input = ""

    @ObservationIgnored private let reader: PackReader
    @ObservationIgnored private let store: RecordStore
    @ObservationIgnored private var player: AudioPlayer?

    init(title: String, entries: [SpellingDrill.Entry], reader: PackReader, store: RecordStore) {
        self.title = title
        self.reader = reader
        self.store = store
        drill = SpellingDrill(entries)
    }

    /// Every word that was misspelled and not yet spelled correctly.
    static func mistakes(reader: PackReader, store: RecordStore) async throws -> SpellingRun {
        var entries: [SpellingDrill.Entry] = []
        for (unitID, items) in store.spellingMistakes().sorted(by: { $0.key < $1.key }) {
            entries += try await reader.spelling(unitID).items.filter { items.contains($0.id) }.map { .init(unitID: unitID, item: $0) }
        }
        return SpellingRun(title: String(localized: "Practise Misspelled Words"), entries: entries, reader: reader, store: store)
    }

    var audioPaths: [String] { drill.queue.flatMap { [$0.item.sentenceAudio, $0.item.wordAudio].compactMap { $0 } } }

    /// Return checks first, then moves on.
    func confirm() {
        guard let current = drill.current else { return }
        if drill.feedback != nil {
            drill.advance()
            input = ""
        } else if !input.trimmingCharacters(in: .whitespaces).isEmpty, let isCorrect = drill.check(input) {
            store.recordSpelling(unitID: current.unitID, itemID: current.item.id, isCorrect: isCorrect)
        }
    }

    func reveal() {
        guard let current = drill.current, drill.feedback == nil else { return }
        _ = drill.check("")
        store.recordSpelling(unitID: current.unitID, itemID: current.item.id, isCorrect: false)
    }

    func play(_ path: String?) async {
        player?.pause()
        guard let path else { return }
        do {
            let next = try AudioPlayer(tracks: [.init(data: try await reader.data(at: path), path: path)])
            guard !Task.isCancelled else { return }
            player = next
            next.play()
            audioError = nil
        } catch { audioError = String(localized: "Can’t play the audio: \(error.localizedDescription)") }
    }

    func stop() { player?.pause() }
}

struct SpellingScreen: View {
    @Environment(Navigator.self) private var navigator
    @Environment(LibraryModel.self) private var library
    @FocusState private var isFocused: Bool
    @State var run: SpellingRun

    var body: some View {
        VStack(spacing: 0) {
            ProgressView(value: Double(run.drill.finishedCount), total: Double(max(run.drill.total, 1)))
                .padding(.horizontal, 24).padding(.top, 16)
                .accessibilityLabel("Progress")
            Group {
                if let entry = run.drill.current { card(entry) } else { summary }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(.background)
        .navigationTitle(run.title)
        .navigationSubtitle("\(run.drill.finishedCount) / \(run.drill.total)")
        .toolbar {
            ToolbarItem(placement: .navigation) {
                Button("Back", systemImage: "chevron.left") { navigator.close() }.accessibilityIdentifier("close-activity")
            }
        }
        // The online edition fetches the audio of the whole set first, so that moving on doesn't have to wait.
        .task { try? await library.prepare(run.audioPaths) { _ in } }
        .onDisappear { run.stop() }
    }

    private func card(_ entry: SpellingDrill.Entry) -> some View {
        let item = entry.item
        return VStack(spacing: 24) {
            HStack(spacing: 12) {
                Button("Play Sentence", systemImage: "speaker.wave.2") { Task { await run.play(item.sentenceAudio) } }
                    .keyboardShortcut("r")
                    .disabled(item.sentenceAudio == nil)
                Button("Play Word", systemImage: "textformat.abc") { Task { await run.play(item.wordAudio) } }
                    .keyboardShortcut("r", modifiers: [.command, .shift])
                    .disabled(item.wordAudio == nil)
            }
            InlineFlow(inlines: [.text(item.prefix), .blank(0), .text(item.suffix)], centered: true) { _ in field }
                .font(.title2)
            if let translation = item.translation { Text(translation).foregroundStyle(.secondary).multilineTextAlignment(.center) }
            feedback(item)
            if let error = run.audioError { Text(error).font(.caption).foregroundStyle(.red) }
        }
        .padding(32)
        .frame(maxWidth: 680)
        .task(id: run.drill.queue.map(\.id)) {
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
        switch run.drill.feedback {
        case nil: .accentColor
        case .correct: .green
        case .wrong: .red
        }
    }

    @ViewBuilder
    private func feedback(_ item: SpellingSet.Item) -> some View {
        VStack(spacing: 12) {
            switch run.drill.feedback {
            case nil:
                HStack {
                    Button("Show Answer") { run.reveal() }
                    Button("Check") { run.confirm() }.buttonStyle(.borderedProminent)
                }
            case .correct:
                Label("Correct", systemImage: "checkmark.circle.fill").foregroundStyle(.green).font(.title3)
                meaning(item)
                Button("Continue") { run.confirm() }.buttonStyle(.borderedProminent)
            case .wrong:
                Text(item.answers.joined(separator: " / ")).font(.title2.bold()).foregroundStyle(.green).textSelection(.enabled)
                meaning(item)
                Text("It will come up again later").font(.caption).foregroundStyle(.secondary)
                Button("Continue") { run.confirm() }.buttonStyle(.borderedProminent)
            }
        }
        .frame(minHeight: 140, alignment: .top)
    }

    @ViewBuilder
    private func meaning(_ item: SpellingSet.Item) -> some View {
        if let meaning = item.meaning { Text(meaning).foregroundStyle(.secondary) }
    }

    private var summary: some View {
        ContentUnavailableView {
            Label(run.drill.total == 0 ? "No Words to Practise" : "All Words Spelled Correctly", systemImage: "checkmark.seal")
        } description: {
            if run.drill.total > 0 { Text("\(run.drill.total) words, \(run.drill.firstTryCount) right the first time.") }
        } actions: {
            Button("Back") { navigator.close() }.buttonStyle(.borderedProminent)
        }
    }
}
