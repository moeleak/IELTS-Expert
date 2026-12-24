import Observation

/// Listening to a recording sentence by sentence, with an optional dictation. Sentences are named by their index in the transcript.
@Observable
public final class IntensiveRun: Synced {
    @ObservationIgnored public let core: CoreIntensiveRun
    @ObservationIgnored public let unit: ExamUnit
    @ObservationIgnored public let audio: AudioPlayer
    @ObservationIgnored public let sentences: [TranscriptSentence]

    /// The index of the current sentence. Recordings start with a few seconds of silence, which count towards the first one.
    public private(set) var current: Int?
    /// The results of the sentences that were checked.
    public private(set) var results: [Int: [DictationWord]] = [:]
    /// What has been typed for each sentence.
    public private(set) var inputs: [Int: String] = [:]
    private var loops = false
    private var dictates = false

    @ObservationIgnored private let group: SyncGroup
    @ObservationIgnored private var revision: UInt64?

    init(_ core: CoreIntensiveRun, group: SyncGroup) {
        self.core = core
        self.group = group
        unit = core.unit()
        audio = AudioPlayer(core.audio(), group: group)
        sentences = core.sentences()
        group.add(audio, self)
        sync()
    }

    public var isLooping: Bool {
        get { loops }
        set { group.change { core.setLooping(isLooping: newValue) } }
    }

    /// Dictation hides the text and plays one sentence at a time.
    public var isDictating: Bool {
        get { dictates }
        set { group.change { core.setDictating(isDictating: newValue) } }
    }

    /// `start`: the start of a word in milliseconds, to play from there.
    public func play(_ sentence: TranscriptSentence, from start: Int? = nil) { group.change { core.play(sentence: sentence.index, start: start) } }
    public func toggle() { group.change { core.toggle() } }
    /// Plays the current sentence again.
    public func repeatSentence() { group.change { core.repeat() } }
    public func move(by offset: Int) { group.change { core.moveBy(offset: offset) } }

    public func type(_ text: String, for sentence: TranscriptSentence) {
        core.setInput(sentence: sentence.index, text: text)
        update(\.inputs[sentence.index], to: text)
    }

    /// Compares what has been typed with the sentence.
    public func check(_ sentence: TranscriptSentence) { group.change { core.check(sentence: sentence.index) } }
    /// Removes the result and plays the sentence again.
    public func retry(_ sentence: TranscriptSentence) { group.change { core.retry(sentence: sentence.index) } }

    /// Stops everything when the screen or the app closes. Nothing works any more after that.
    public func close() {
        group.change { core.close() }
        group.remove(audio, self)
    }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.current, to: state.current)
        update(\.results, to: state.results)
        update(\.loops, to: state.isLooping)
        update(\.dictates, to: state.isDictating)
    }
}
