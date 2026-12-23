import IELTSPackKit
import SwiftData
import SwiftUI

/// Loads what an activity needs, then shows its screen.
struct ActivityView: View {
    @Environment(LibraryModel.self) private var library
    @Environment(\.modelContext) private var context
    let activity: Activity
    let content: LibraryContent

    private var reader: PackReader { content.reader }
    private var store: RecordStore { RecordStore(context: context, packID: content.packID) }

    var body: some View {
        switch activity {
        case .exercise(let id):
            LoadingView(paths: library.paths(forExam: id)) {
                try await ExamRun.exercise(unitID: id, content: content, store: store)
            } content: { ExamScreen(run: $0) }
        case .practice(let id):
            LoadingView(paths: library.paths(forExam: id)) {
                try await ExamRun.practice(unitID: id, content: content, store: store)
            } content: { ExamScreen(run: $0) }
        case .attempt(let id):
            if let attempt = store.attempt(id) {
                LoadingView(paths: attempt.unitIDs.flatMap(library.paths(forExam:)) + ExamRun.guidance(for: attempt, content: content)) {
                    try await ExamRun.resume(attempt, content: content, store: store)
                } content: { ExamScreen(run: $0) }
            } else {
                MissingContent(message: String(localized: "This attempt no longer exists."))
            }
        case .mock(let subject, let ids):
            LoadingView(paths: ids.flatMap(library.paths(forExam:)) + ExamRun.guidance(for: subject, content: content)) {
                try await ExamRun.mock(subject, unitIDs: ids, content: content, store: store)
            } content: { ExamScreen(run: $0) }
        case .mistake(let id, let number, let response):
            LoadingView(paths: library.paths(forExam: id)) {
                try await ExamRun.mistake(unitID: id, number: number, response: response, content: content, store: store)
            } content: { ExamScreen(run: $0) }
        case .writing(let id):
            LoadingView(paths: [PackPath.writing(id)]) {
                WritingRun(tasks: [try await reader.writing(id)], isMock: false, store: store)
            } content: { WritingScreen(run: $0) }
        case .writingMock(let ids):
            LoadingView(paths: ids.map(PackPath.writing)) {
                var tasks: [WritingTask] = []
                for id in ids { tasks.append(try await reader.writing(id)) }
                return WritingRun(tasks: tasks, isMock: true, store: store)
            } content: { WritingScreen(run: $0) }
        case .intensive(let id):
            LoadingView(paths: library.paths(forExam: id)) {
                let unit = try await reader.exam(id)
                guard let path = unit.audio else { throw PackError.entryNotFound("\(unit.title) (audio)") }
                let audio = try AudioPlayer(tracks: [.init(data: try await reader.data(at: path), path: path, unitIndex: 0)])
                return IntensiveRun(unit: unit, transcript: try await reader.transcript(id), audio: audio)
            } content: { IntensiveScreen(run: $0) }
        case .spelling(let id):
            LoadingView(paths: [PackPath.spelling(id)]) {
                let set = try await reader.spelling(id)
                return SpellingRun(title: set.title, entries: set.items.map { .init(unitID: id, item: $0) }, reader: reader, store: store)
            } content: { SpellingScreen(run: $0) }
        case .spellingMistakes:
            LoadingView(paths: []) {
                try await SpellingRun.mistakes(reader: reader, store: store)
            } content: { SpellingScreen(run: $0) }
        case .recall(let id):
            LoadingView(paths: [PackPath.recall(id)]) { try await reader.recall(id) } content: { RecallScreen(document: $0) }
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
            do {
                try await library.prepare(paths) { progress in Task { @MainActor in self.progress = progress } }
                value = try await load()
            } catch is CancellationError {
            } catch { self.error = error.localizedDescription }
        }
    }

    @ViewBuilder
    private var loading: some View {
        VStack(spacing: 12) {
            if let progress, progress.total > 0 {
                ProgressView(value: progress.fraction) {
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
