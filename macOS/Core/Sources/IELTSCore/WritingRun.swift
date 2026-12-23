import Foundation
import Observation

/// A single writing practice, or a mock exam with Tasks 1 and 2.
@Observable
public final class WritingRun: Synced {
    @ObservationIgnored public let core: CoreWritingRun
    @ObservationIgnored public let tasks: [WritingTask]
    @ObservationIgnored public let isMock: Bool
    @ObservationIgnored public let limit: TimeInterval
    @ObservationIgnored public let packID: String
    /// The notes panel of the exam style.
    @ObservationIgnored public let notes: ExamNotes

    public private(set) var elapsed: TimeInterval = 0
    /// A practice may go over time; the value is negative then.
    public private(set) var remaining: TimeInterval = 0
    public private(set) var isSubmitted = false
    /// False while a finished version waits for a disk with free space.
    public private(set) var isSaved = true
    /// One for each task.
    public private(set) var wordCounts: [Int] = []
    public private(set) var canSubmit = false
    /// The average completion of the word counts, up to 1.
    public private(set) var progress = 0.0
    private var shownIndex = 0
    private var shownTexts: [String] = []

    @ObservationIgnored private let group: SyncGroup
    @ObservationIgnored private var revision: UInt64?

    init(_ core: CoreWritingRun, group: SyncGroup) {
        self.core = core
        self.group = group
        tasks = core.tasks()
        isMock = core.isMock()
        limit = core.limit()
        packID = core.packId()
        notes = ExamNotes(core.notes(), group: group)
        group.add(notes, self)
        sync()
    }

    /// The task on the screen.
    public var index: Int {
        get { shownIndex }
        set { group.change { core.setIndex(index: newValue) } }
    }

    /// One for each task. It is saved once nothing was typed for a second.
    public var texts: [String] {
        get { shownTexts }
        set {
            group.change {
                for (index, text) in newValue.enumerated() where index < shownTexts.count && text != shownTexts[index] { core.write(text: text, index: index) }
            }
        }
    }

    public var task: WritingTask { tasks[index] }
    public var wordCount: Int { wordCounts[index] }

    /// Lets the library count the time, save what was typed, and submit a mock exam when its time is up. It runs as long as the screen is there.
    public func runClock() async {
        while !Task.isCancelled {
            do { try await Task.sleep(for: .seconds(1)) } catch { return }
            group.change { core.tick() }
        }
    }

    public func save() { group.change { core.save() } }
    public func submit() { group.change { core.submit() } }
    /// Starts a new draft from a finished version; the old version stays in the history.
    public func startNewDraft(keepingText: Bool) { group.change { core.startNewDraft(keepsText: keepingText) } }
    /// Leaves without keeping anything. Close it after that.
    public func discard() { group.change { core.discard() } }

    /// Saves when the screen or the app closes. Nothing works any more after that.
    public func close() {
        group.change { core.close() }
        group.remove(notes, self)
    }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.shownIndex, to: state.index)
        update(\.elapsed, to: state.elapsed)
        update(\.remaining, to: state.remaining)
        update(\.isSubmitted, to: state.isSubmitted)
        update(\.isSaved, to: state.isSaved)
        update(\.shownTexts, to: state.texts)
        update(\.wordCounts, to: state.wordCounts)
        update(\.canSubmit, to: state.canSubmit)
        update(\.progress, to: state.progress)
    }
}
