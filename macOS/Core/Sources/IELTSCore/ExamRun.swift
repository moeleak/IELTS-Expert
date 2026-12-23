import Foundation
import Observation

/// A listening or reading exercise: connects the answers, the audio and the records. `Practice` opens it, and the screen closes it.
@Observable
public final class ExamRun: Synced {
    @ObservationIgnored public let core: CoreExamRun
    @ObservationIgnored public let session: ExamSession
    /// Nil for reading.
    @ObservationIgnored public let audio: AudioPlayer?
    /// The notes panel of the exam style.
    @ObservationIgnored public let notes: ExamNotes
    /// By the id of the unit; empty for reading.
    @ObservationIgnored public let transcripts: [String: Transcript]
    @ObservationIgnored public let title: String
    @ObservationIgnored public let packID: String

    /// The clock runs. In the exam style, listening starts with a click on Play.
    public private(set) var hasStarted = false
    public private(set) var isLiveMock = false
    /// A single question opened from the mistakes list has no overall score.
    public private(set) var showsScore = false
    public private(set) var band: Double?
    /// A mock exam that has begun can be saved or discarded; everything else closes at once.
    public private(set) var asksBeforeLeaving = false
    public private(set) var canRetake = false
    /// The recording of a mock exam is playing.
    public private(set) var isListening = false
    /// What the recording of a mock exam is doing, for the native appearance.
    public private(set) var recordingStatus = ""
    /// Progress, or the result in a review.
    public private(set) var summary = ""
    /// False while a submitted attempt waits for a disk with free space.
    public private(set) var isSaved = true
    /// The index of the sentence that is playing; a pause belongs to the sentence before it.
    public private(set) var currentSentence: Int?

    @ObservationIgnored private let group: SyncGroup
    @ObservationIgnored private var revision: UInt64?

    init(_ core: CoreExamRun, group: SyncGroup) {
        self.core = core
        self.group = group
        session = ExamSession(core.session(), group: group)
        audio = core.audio().map { AudioPlayer($0, group: group) }
        notes = ExamNotes(core.notes(), group: group)
        transcripts = core.transcripts()
        title = core.title()
        packID = core.packId()
        group.add(session, audio, notes, self)
        sync()
    }

    // MARK: Progress

    /// Whether the notice of the exam style waits for a click on Play. Until then nothing below it reacts.
    public func isWaiting(in appearance: ExamAppearance) -> Bool {
        _ = (hasStarted, session.grade)
        return core.isWaiting(appearance: appearance)
    }

    /// Whether buttons and shortcuts may use the player: not while the notice waits for Play, nor in a mock exam.
    public func canControlAudio(in appearance: ExamAppearance) -> Bool {
        _ = (hasStarted, session.grade)
        return core.canControlAudio(appearance: appearance)
    }

    /// Starts the clock, and the audio of a mock exam from where it stopped the last time. Only the first call counts.
    public func start() { group.change { core.start() } }

    /// The click on Play.
    public func play() { group.change { core.play() } }

    /// Lets the library count the time, save, and submit a mock exam when its time is up. It runs as long as the screen is there, also in a review, where a record may still wait for free space.
    public func runClock() async {
        while !Task.isCancelled {
            do { try await Task.sleep(for: .seconds(1)) } catch { return }
            group.change { core.tick() }
        }
    }

    /// Every answer is saved at once, and the time every ten seconds.
    public func save() { group.change { core.save() } }
    public func submit() { group.change { core.submit() } }
    /// Leaves without keeping anything. Close it after that.
    public func discard() { group.change { core.discard() } }

    /// Saves and stops when the screen or the app closes. Nothing works any more after that.
    public func close() {
        group.change { core.close() }
        group.remove(session, audio, notes, self)
    }

    // MARK: Review

    /// Highlights the sentence with the answer; listening also starts playing from it.
    public func locate(_ question: Question) { group.change { core.locate(number: question.number) } }
    /// Plays from a sentence of the unit on the screen.
    public func play(_ sentence: TranscriptSentence) { group.change { core.playSentence(index: sentence.index) } }

    func sync() {
        if audio != nil { update(\.currentSentence, to: core.currentSentence()) }
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.hasStarted, to: state.hasStarted)
        update(\.isLiveMock, to: state.isLiveMock)
        update(\.showsScore, to: state.showsScore)
        update(\.band, to: state.band)
        update(\.asksBeforeLeaving, to: state.asksBeforeLeaving)
        update(\.canRetake, to: state.canRetake)
        update(\.isListening, to: state.isListening)
        update(\.recordingStatus, to: state.recordingStatus)
        update(\.summary, to: state.summary)
        update(\.isSaved, to: state.isSaved)
    }
}
