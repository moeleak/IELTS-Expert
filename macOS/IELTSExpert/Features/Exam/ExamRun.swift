import Foundation
import IELTSPackKit
import Observation

/// Connects the answers, audio and storage: timing, autosaving and submitting.
@Observable
final class ExamRun {
    let session: ExamSession
    let audio: AudioPlayer?
    let transcripts: [String: Transcript]
    let title: String
    let packID: String
    /// Opened from the mistakes list for viewing only; creates no record.
    private let attempt: Attempt?
    @ObservationIgnored private let store: RecordStore
    @ObservationIgnored private var isStored: Bool
    @ObservationIgnored private var isDiscarded = false
    @ObservationIgnored private var secondsSinceSave: TimeInterval = 0

    private init(units: [ExamUnit], attempt: Attempt?, session: ExamSession, content: LibraryContent, store: RecordStore, title: String) async throws {
        self.session = session
        self.attempt = attempt
        self.store = store
        self.title = title
        packID = content.packID
        isStored = attempt?.modelContext != nil

        var transcripts: [String: Transcript] = [:]
        var tracks: [AudioPlayer.Track] = []
        if session.subject == .listening {
            for (index, unit) in units.enumerated() {
                transcripts[unit.id] = try await content.reader.transcript(unit.id)
                guard let path = unit.audio else { throw PackError.entryNotFound("\(unit.title) (audio)") }
                tracks.append(.init(data: try await content.reader.data(at: path), path: path, unitIndex: index))
            }
            if session.isMock, !session.isReview {
                if let path = content.catalog.introAudio { tracks.insert(.init(data: try await content.reader.data(at: path), path: path), at: 0) }
                if let path = content.catalog.outroAudio { tracks.append(.init(data: try await content.reader.data(at: path), path: path)) }
            }
        }
        self.transcripts = transcripts
        audio = tracks.isEmpty ? nil : try AudioPlayer(tracks: tracks)
        audio?.stopsAfterTrack = !isLiveMock
        if session.isMock, !session.isReview {
            session.timeLimit = audio.map { $0.totalDuration + MockPaper.listeningReview } ?? TimeInterval(MockPaper.minutes * 60)
        }
    }

    // MARK: Creation

    /// Continues the unfinished attempt of a unit. Without one, reviews the last submitted attempt, or starts the first one.
    static func exercise(unitID: String, content: LibraryContent, store: RecordStore) async throws -> ExamRun {
        let unfinished = store.unfinishedPractice(unitID: unitID)
        // The first version left records without answers, and so does an app that is killed. They must not hide the review.
        if unfinished?.isEmpty ?? true, let submitted = store.submittedPractice(unitID: unitID) {
            if let unfinished { store.delete(unfinished) }
            return try await resume(submitted, content: content, store: store)
        }
        return try await practice(unitID: unitID, content: content, store: store)
    }

    /// Continues the unfinished attempt of a unit, or starts a new one.
    static func practice(unitID: String, content: LibraryContent, store: RecordStore) async throws -> ExamRun {
        if let unfinished = store.unfinishedPractice(unitID: unitID) { return try await resume(unfinished, content: content, store: store) }
        let unit = try await content.reader.exam(unitID)
        let attempt = Attempt(packID: content.packID, subject: unit.subject, isMock: false, title: unit.title, unitIDs: [unitID], total: unit.questions.count)
        return try await ExamRun(units: [unit], attempt: attempt, session: ExamSession(units: [unit]), content: content, store: store, title: unit.title)
    }

    static func mock(_ subject: Subject, unitIDs: [String], content: LibraryContent, store: RecordStore) async throws -> ExamRun {
        let units = try await units(unitIDs, content: content)
        let title = subject.mockTitle
        let attempt = Attempt(
            packID: content.packID, subject: subject, isMock: true, title: title, unitIDs: unitIDs, total: units.reduce(0) { $0 + $1.questions.count })
        return try await ExamRun(units: units, attempt: attempt, session: ExamSession(units: units, isMock: true), content: content, store: store, title: title)
    }

    /// Continues an unsubmitted attempt or reviews a submitted one.
    static func resume(_ attempt: Attempt, content: LibraryContent, store: RecordStore) async throws -> ExamRun {
        let units = try await units(attempt.unitIDs, content: content)
        let session = ExamSession(
            units: units, isMock: attempt.isMock, responses: attempt.responses, flagged: Set(attempt.flagged), elapsed: attempt.elapsed,
            isSubmitted: attempt.submittedAt != nil)
        return try await ExamRun(units: units, attempt: attempt, session: session, content: content, store: store,
            title: attempt.isMock ? attempt.subject.mockTitle : attempt.title)
    }

    static func mistake(unitID: String, number: Int, response: String, content: LibraryContent, store: RecordStore) async throws -> ExamRun {
        let unit = try await content.reader.exam(unitID)
        let session = ExamSession(units: [unit], responses: response.isEmpty ? [:] : [number: response], isSubmitted: true)
        session.go(to: number)
        return try await ExamRun(units: [unit], attempt: nil, session: session, content: content, store: store, title: unit.title)
    }

    /// A listening mock exam also needs the opening and closing audio.
    static func guidance(for subject: Subject, content: LibraryContent) -> [String] {
        subject == .listening ? [content.catalog.introAudio, content.catalog.outroAudio].compactMap { $0 } : []
    }

    static func guidance(for attempt: Attempt, content: LibraryContent) -> [String] {
        attempt.isMock && attempt.submittedAt == nil ? guidance(for: attempt.subject, content: content) : []
    }

    private static func units(_ ids: [String], content: LibraryContent) async throws -> [ExamUnit] {
        var units: [ExamUnit] = []
        for id in ids { units.append(try await content.reader.exam(id)) }
        return units
    }

    // MARK: Progress

    var isLiveMock: Bool { session.isMock && !session.isReview }
    /// A single question opened from the mistakes list has no overall score.
    var showsScore: Bool { attempt != nil && session.isReview }
    var band: Double? { session.grade.flatMap { BandScale.estimate(session.subject, correct: $0.correct, total: $0.total) } }

    /// Advances the clock every second. Time spent asleep doesn't count.
    func runClock() async {
        guard !session.isReview else { return }
        if session.isMock {
            save(force: true)
            audio?.seekOverall(to: session.elapsed)
            if session.elapsed < audio?.totalDuration ?? 0 { audio?.play() }
        }
        let clock = SuspendingClock()
        var last = clock.now
        while !Task.isCancelled, !session.isReview {
            do { try await Task.sleep(for: .seconds(1), clock: clock) } catch { return }
            let now = clock.now
            let seconds = TimeInterval((now - last).components.seconds) + Double((now - last).components.attoseconds) / 1e18
            last = now
            if session.advance(by: seconds) {
                submit()
                return
            }
            secondsSinceSave += seconds
            if secondsSinceSave >= 10 { save() }
        }
    }

    /// A practice without answers leaves no record; a mock exam is saved from the start.
    func save(force: Bool = false) {
        guard let attempt, !session.isReview, !isDiscarded else { return }
        secondsSinceSave = 0
        guard isStored || force || !isEmpty else { return }
        write(to: attempt)
        store.save()
    }

    /// Saves and stops when the screen or the app closes.
    func close() {
        audio?.pause()
        save()
        // The last answer was removed again. The empty record would hide the review of the attempt before it.
        if isStored, !isDiscarded, !session.isReview, !session.isMock, isEmpty { discard() }
    }

    private var isEmpty: Bool { session.responses.isEmpty && session.flagged.isEmpty }

    func submit() {
        guard !session.isReview else { return }
        audio?.pause()
        audio?.stopsAfterTrack = true
        let grade = session.submit()
        if let attempt {
            write(to: attempt)
            store.submit(attempt, units: session.units, grade: grade)
        }
        audio?.select(unit: session.unitIndex)
    }

    func discard() {
        audio?.pause()
        if let attempt, isStored { store.delete(attempt) }
        isDiscarded = true
    }

    private func write(to attempt: Attempt) {
        if !isStored {
            store.context.insert(attempt)
            isStored = true
        }
        attempt.responses = session.responses
        attempt.flagged = session.flagged.sorted()
        attempt.elapsed = session.elapsed
        attempt.updatedAt = .now
    }

    // MARK: Review

    /// Highlights the sentence with the answer; listening also starts playing from it.
    func locate(_ question: Question) {
        session.locate(question)
        guard session.subject == .listening, let range = question.evidenceRange, let audio,
              let sentence = transcripts[session.unit.id]?.sentences.first(where: { $0.index == range.lowerBound }) else { return }
        play(sentence, on: audio)
    }

    func play(_ sentence: Transcript.Sentence, on audio: AudioPlayer) {
        audio.select(unit: session.unitIndex)
        audio.seek(to: Double(sentence.start) / 1000)
        audio.play()
    }
}
