import IELTSCore
import SwiftUI

extension EnvironmentValues {
    /// The question pack of the exercise on the screen, for its pictures.
    @Entry var packContent: LibraryContent?
}

/// Loads what an activity needs, then shows its screen.
struct ActivityView: View {
    /// Stays the same while the activity is open, also when another pack is opened meanwhile.
    @State private var practice: Practice
    private let activity: Activity

    init(activity: Activity, practice: Practice) {
        _practice = State(initialValue: practice)
        self.activity = activity
    }

    var body: some View {
        Group {
            if let paths = practice.paths(for: activity) { screen(paths) } else { MissingContent(message: String(localized: "This attempt no longer exists.")) }
        }
        .environment(practice.store)
        .environment(\.packContent, practice.content)
    }

    @ViewBuilder
    private func screen(_ paths: [String]) -> some View {
        switch activity {
        case .exercise(let id):
            LoadingView(paths: paths) { try await practice.exercise(unitID: id) } content: { ExamScreen(run: $0) }
        case .practice(let id):
            LoadingView(paths: paths) { try await practice.practice(unitID: id) } content: { ExamScreen(run: $0) }
        case .resume(let id):
            LoadingView(paths: paths) { try await practice.resume(id) } content: { ExamScreen(run: $0) }
        case .mock(let subject, let ids):
            LoadingView(paths: paths) { try await practice.mock(subject, unitIDs: ids) } content: { ExamScreen(run: $0) }
        case .mistake(let id, let number, let response):
            LoadingView(paths: paths) { try await practice.mistake(unitID: id, number: number, response: response) } content: { ExamScreen(run: $0) }
        case .writing(let id):
            LoadingView(paths: paths) { try await practice.writing(unitIDs: [id], isMock: false) } content: { WritingScreen(run: $0) }
        case .writingMock(let ids):
            LoadingView(paths: paths) { try await practice.writing(unitIDs: ids, isMock: true) } content: { WritingScreen(run: $0) }
        case .intensive(let id):
            LoadingView(paths: paths) { try await practice.intensive(unitID: id) } content: { IntensiveScreen(run: $0) }
        case .spelling(let id):
            LoadingView(paths: paths) { try await practice.spelling(unitID: id) } content: { SpellingScreen(run: $0) }
        case .spellingMistakes:
            LoadingView(paths: paths) { try await practice.spellingMistakes() } content: { SpellingScreen(run: $0) }
        case .recall(let id):
            LoadingView(paths: paths) { try await practice.recall(unitID: id) } content: { RecallScreen(document: $0) }
        }
    }
}

struct MissingContent: View {
    @Environment(Navigator.self) private var navigator
    let message: String

    var body: some View {
        ContentUnavailableView {
            Label("Can’t Open", systemImage: "exclamationmark.triangle")
        } description: {
            Text(message)
        } actions: {
            Button("Back") { navigator.close() }
        }
    }
}

struct LoadingView<Value, Content: View>: View {
    @Environment(LibraryModel.self) private var library
    @Environment(Navigator.self) private var navigator
    @State private var progress: DownloadProgress?
    @State private var value: Value?
    @State private var error: String?
    @State private var attempt = 0

    let paths: [String]
    let load: () async throws -> Value
    @ViewBuilder let content: (Value) -> Content

    var body: some View {
        Group {
            if let value {
                content(value)
            } else if let error {
                ContentUnavailableView {
                    Label("Can’t Load", systemImage: library.isStreaming ? "wifi.exclamationmark" : "exclamationmark.triangle")
                } description: {
                    Text(library.isStreaming ? String(localized: "\(error)\nThis content hasn’t been downloaded yet. Connect to the internet to load it.") : error)
                } actions: {
                    Button("Try Again") {
                        self.error = nil
                        attempt += 1
                    }
                    .buttonStyle(.borderedProminent)
                    Button("Back") { navigator.close() }
                }
            } else {
                loading
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .task(id: attempt) {
            // The window has come back with the exercise that was open in it.
            guard value == nil else { return }
            do {
                try await library.prepare(paths) { progress = $0 }
                value = try await load()
            } catch is CancellationError {
            } catch { self.error = error.localizedDescription }
        }
    }

    @ViewBuilder
    private var loading: some View {
        VStack(spacing: 12) {
            if let progress, progress.total > 0 {
                ProgressView(value: progress.fraction()) {
                    Text("Downloading")
                } currentValueLabel: {
                    Text("\(progress.received.formattedSize) / \(progress.total.formattedSize)").monospacedDigit()
                }
                .frame(width: 280)
            } else {
                ProgressView()
            }
            Button("Cancel") { navigator.close() }
        }
    }
}
