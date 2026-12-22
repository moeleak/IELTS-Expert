import IELTSPackKit
import SwiftUI

struct IntensiveScreen: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    @State var run: IntensiveRun

    var body: some View {
        VStack(spacing: 0) {
            ScrollViewReader { proxy in
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 6) {
                        ForEach(run.sentences) { sentence in
                            IntensiveRow(run: run, sentence: sentence, isCurrent: sentence.index == run.current).id(sentence.index)
                        }
                    }
                    .padding(24)
                    .frame(maxWidth: 860)
                    .frame(maxWidth: .infinity)
                }
                .onChange(of: run.current) { withAnimation { proxy.scrollTo(run.current, anchor: .center) } }
            }
            .background {
                // While looping or in dictation, the user decides which sentence is current.
                if !run.isLooping, !run.isDictating { SentenceTracker(audio: run.audio, sentences: run.sentences, current: $run.current) }
            }
            .background(.background)
            Divider()
            controls
            AudioBar(audio: run.audio, isLocked: false)
        }
        .font(.system(size: textSize))
        .navigationTitle(run.unit.title)
        .navigationSubtitle(run.unit.titleZh ?? String(localized: "Intensive Listening"))
        .focusedSceneValue(\.audioPlayer, run.audio)
        .onDisappear { run.audio.pause() }
        .toolbar {
            ToolbarItem(placement: .navigation) {
                Button("Back", systemImage: "chevron.left") { navigator.close() }.accessibilityIdentifier("close-activity")
            }
            ToolbarItem { TextSizeButton() }
        }
    }

    private var controls: some View {
        HStack(spacing: 16) {
            Button("Previous Sentence", systemImage: "backward.end") { run.move(by: -1) }.keyboardShortcut(.upArrow, modifiers: .command)
            Button("Repeat Sentence", systemImage: "arrow.counterclockwise") { if let sentence = run.currentSentence { run.play(sentence) } }
                .keyboardShortcut("r")
            Button("Next Sentence", systemImage: "forward.end") { run.move(by: 1) }.keyboardShortcut(.downArrow, modifiers: .command)
            Spacer()
            Toggle("Loop Sentence", systemImage: "repeat.1", isOn: $run.isLooping).disabled(run.isDictating)
            Toggle("Dictation", systemImage: "keyboard", isOn: $run.isDictating).accessibilityIdentifier("dictation")
        }
        .toggleStyle(.button)
        .font(.body)
        .padding(.horizontal, 16)
        .padding(.top, 10)
    }
}

private struct IntensiveRow: View {
    let run: IntensiveRun
    let sentence: Transcript.Sentence
    let isCurrent: Bool

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 12) {
            Button((Double(sentence.start) / 1000).clock) { run.play(sentence) }
                .buttonStyle(.borderless)
                .font(.caption.monospacedDigit())
                .frame(width: 44, alignment: .trailing)
                .help("Play from this sentence")
            text.frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 6)
        .background(isCurrent ? Color.accentColor.opacity(0.1) : .clear, in: .rect(cornerRadius: 8))
        .accessibilityIdentifier("intensive-\(sentence.index)")
    }

    @ViewBuilder
    private var text: some View {
        if run.isDictating {
            if let result = run.results[sentence.index] {
                DictationResult(words: result) { run.retry(sentence) }
            } else if isCurrent {
                DictationField(run: run, sentence: sentence)
            } else {
                Text("— — —").foregroundStyle(.tertiary).contentShape(.rect).onTapGesture { run.play(sentence) }
            }
        } else if isCurrent {
            WordHighlightText(run: run, sentence: sentence)
        } else {
            Text(sentence.text).contentShape(.rect).onTapGesture { run.play(sentence) }
        }
    }
}

/// Highlights word by word. Every word is a link that starts playback from it.
private struct WordHighlightText: View {
    let run: IntensiveRun
    let sentence: Transcript.Sentence

    var body: some View {
        let now = run.audio.currentTime * 1000
        let spoken = sentence.words.lastIndex { Double($0.start) <= now }
        Text(attributed(spoken: spoken))
            .fontWeight(.medium)
            .tint(.primary)
            .environment(\.openURL, OpenURLAction { url in
                guard let index = Int(url.absoluteString.dropFirst("word:".count)), sentence.words.indices.contains(index) else { return .discarded }
                run.play(sentence, from: sentence.words[index].start)
                return .handled
            })
    }

    private func attributed(spoken: Int?) -> AttributedString {
        sentence.words.enumerated().reduce(into: AttributedString()) { result, item in
            var word = AttributedString(item.element.text)
            word.link = URL(string: "word:\(item.offset)")
            if item.offset == spoken { word.backgroundColor = .accentColor.opacity(0.35) }
            result += word + AttributedString(" ")
        }
    }
}

private struct DictationField: View {
    @FocusState private var isFocused: Bool
    @Bindable var run: IntensiveRun
    let sentence: Transcript.Sentence

    var body: some View {
        HStack {
            TextField("Type what you hear, then press Return to check", text: Binding(get: { run.inputs[sentence.index] ?? "" }, set: { run.inputs[sentence.index] = $0 }), axis: .vertical)
                .textFieldStyle(.roundedBorder)
                .autocorrectionDisabled()
                .focused($isFocused)
                .onSubmit { run.check(sentence) }
                .accessibilityIdentifier("dictation-field")
            Button("Check") { run.check(sentence) }
        }
        .onAppear { isFocused = true }
    }
}

private struct DictationResult: View {
    let words: [Dictation.Word]
    let onRetry: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(attributed).textSelection(.enabled)
            HStack(spacing: 12) {
                Text("\(words.count { $0.state == .correct }) / \(words.count { $0.state != .extra }) words correct").foregroundStyle(.secondary)
                Button("Rewrite", action: onRetry).buttonStyle(.link)
            }
            .font(.caption)
        }
    }

    private var attributed: AttributedString {
        words.reduce(into: AttributedString()) { result, word in
            var text = AttributedString(word.text)
            switch word.state {
            case .correct: break
            case .missed:
                text.foregroundColor = .red
                text.underlineStyle = .single
            case .extra:
                text.foregroundColor = .secondary
                text.strikethroughStyle = .single
            }
            result += text + AttributedString(" ")
        }
    }
}
