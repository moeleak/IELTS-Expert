import Observation

/// A spelling drill with its audio and records. Missed words come up again until they are spelled correctly.
@Observable
public final class SpellingRun: Synced {
    @ObservationIgnored public let core: CoreSpellingRun
    @ObservationIgnored public let title: String
    /// The online pack fetches the audio of the whole set first, so that moving on doesn't have to wait.
    @ObservationIgnored public let audioPaths: [String]

    /// The word to spell; nil at the end.
    public private(set) var current: SpellingItem?
    /// Whether the last answer is correct; nil while an answer is expected.
    public private(set) var feedback: Bool?
    public private(set) var total = 0
    public private(set) var finishedCount = 0
    public private(set) var firstTryCount = 0
    public private(set) var audioError: String?
    private var typed = ""

    @ObservationIgnored private let group: SyncGroup
    @ObservationIgnored private var revision: UInt64?

    init(_ core: CoreSpellingRun, group: SyncGroup) {
        self.core = core
        self.group = group
        title = core.title()
        audioPaths = core.audioPaths()
        group.add(self)
        sync()
    }

    public var input: String {
        get { typed }
        set { group.change { core.setInput(text: newValue) } }
    }

    /// Return checks first, then moves on.
    public func confirm() { group.change { core.confirm() } }
    /// Shows the answer, which counts as a mistake.
    public func reveal() { group.change { core.reveal() } }

    /// Plays a sound of the pack and stops the one before. It returns as soon as it plays, or when another one was chosen meanwhile.
    ///
    /// When the task is cancelled before that, the sound doesn't play any more.
    public func play(_ path: String?) async {
        guard let path else { return stop() }
        guard !Task.isCancelled else { return }
        await withTaskCancellationHandler { await core.play(path: path) } onCancel: { [core] in core.stop() }
        group.sync()
    }

    public func stop() { group.change { core.stop() } }

    /// Stops everything when the screen or the app closes. Nothing works any more after that.
    public func close() {
        group.change { core.close() }
        group.remove(self)
    }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.current, to: state.current)
        update(\.typed, to: state.input)
        update(\.feedback, to: state.feedback)
        update(\.total, to: state.total)
        update(\.finishedCount, to: state.finishedCount)
        update(\.firstTryCount, to: state.firstTryCount)
        update(\.audioError, to: state.audioError)
    }
}
