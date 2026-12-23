import Foundation

/// Opens every kind of exercise with a question pack and its records.
///
/// Opening reads the pack and may have to download it. When the task is cancelled, it stops with a `CancellationError`. Everything that was opened has to be closed.
public final class Practice {
    public let content: LibraryContent
    public let store: RecordStore
    private let core: PracticeContext
    private let outputs: OutputFactory

    public init(content: LibraryContent, store: RecordStore, outputs: any AudioOutputs) {
        self.content = content
        self.store = store
        self.outputs = OutputFactory(outputs, group: store.database.group)
        core = PracticeContext(content: content.core, store: store.core)
    }

    // MARK: Exercises

    /// Continues the unfinished attempt of a unit. Without one, reviews the last submitted attempt, or starts the first one.
    public func exercise(unitID: String) async throws -> ExamRun { try await exam { try await core.exercise(unitId: unitID, audio: outputs, cancellation: $0) } }

    /// Continues the unfinished attempt of a unit, or starts a new one.
    public func practice(unitID: String) async throws -> ExamRun { try await exam { try await core.practice(unitId: unitID, audio: outputs, cancellation: $0) } }

    /// Starts a mock exam in listening or reading with one unit for each part.
    public func mock(_ subject: Subject, unitIDs: [String]) async throws -> ExamRun {
        try await exam { try await core.mock(subject: subject, unitIds: unitIDs, audio: outputs, cancellation: $0) }
    }

    /// Continues an unsubmitted attempt or reviews a submitted one.
    public func resume(_ attemptID: UUID) async throws -> ExamRun { try await exam { try await core.resume(attemptId: attemptID, audio: outputs, cancellation: $0) } }

    /// Shows a mistake with its explanation. Creates no record.
    public func mistake(unitID: String, number: Int, response: String) async throws -> ExamRun {
        try await exam { try await core.mistake(unitId: unitID, number: number, response: response, audio: outputs, cancellation: $0) }
    }

    /// A single task, or a mock exam with two.
    public func writing(unitIDs: [String], isMock: Bool) async throws -> WritingRun {
        try await open { try await core.writing(unitIds: unitIDs, isMock: isMock, cancellation: $0) } as: { WritingRun($0, group: $1) }
    }

    public func intensive(unitID: String) async throws -> IntensiveRun {
        try await open { try await core.intensive(unitId: unitID, audio: outputs, cancellation: $0) } as: { IntensiveRun($0, group: $1) }
    }

    public func spelling(unitID: String) async throws -> SpellingRun {
        try await open { try await core.spelling(unitId: unitID, audio: outputs, cancellation: $0) } as: { SpellingRun($0, group: $1) }
    }

    /// Every word that was misspelled and not yet spelled correctly.
    public func spellingMistakes() async throws -> SpellingRun {
        try await open { try await core.spellingMistakes(audio: outputs, cancellation: $0) } as: { SpellingRun($0, group: $1) }
    }

    public func recall(unitID: String) async throws -> RecallDocument { try await cancellable { try await core.recall(unitId: unitID, cancellation: $0) } }

    private func exam(_ call: (Cancellation) async throws -> CoreExamRun) async throws -> ExamRun { try await open(call) { ExamRun($0, group: $1) } }

    private func open<Core: Sendable, Run>(_ call: (Cancellation) async throws -> Core, as make: (Core, SyncGroup) -> Run) async throws -> Run {
        let group = store.database.group
        // Opening an exercise can remove an empty record.
        defer { group.sync() }
        let core = try await cancellable(call)
        // Nobody would close it. Without this class around it, the library does that by itself.
        try Task.checkCancellation()
        return make(core, group)
    }

    // MARK: Preparing

    /// What has to be downloaded before an attempt can be opened.
    public func paths(for attempt: Attempt) -> [String] { core.attemptPaths(attempt: attempt) }
    /// What has to be downloaded before a mock exam in listening or reading can begin.
    public func paths(forMock subject: Subject, unitIDs: [String]) -> [String] { unitIDs.flatMap(content.paths) + content.core.guidancePaths(subject: subject) }

    /// The units of the pack that fit a part of the paper of a mock exam.
    public func paperChoices(_ subject: Subject, part: Int) -> [PaperChoice] { core.paperChoices(subject: subject, part: part) }
    /// Draws one unit at random for each part of a mock exam, preferring ones that haven't been done. Nil when the pack has no unit for a part.
    public func drawPaper(_ subject: Subject) -> [String]? { core.drawPaper(subject: subject) }
}
