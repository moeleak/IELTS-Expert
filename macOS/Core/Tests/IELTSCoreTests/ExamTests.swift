import Foundation
import Testing
@testable import IELTSCore

/// Listening and reading.
struct ExamTests {
    @Test func onlyRealChangesAreAnnounced() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let run = try await fixture.practice.exercise(unitID: "sample-r1")
        defer { run.close() }
        let session = run.session
        let responses = Watcher { session.responses }, flagged = Watcher { session.flagged }, current = Watcher { session.current }
        let elapsed = Watcher { session.elapsed }, count = Watcher { session.answeredCount }, isAnswered = Watcher { session.isAnswered(2) }
        let canStep = Watcher { session.canStep(by: -1) }, summary = Watcher { run.summary }, grade = Watcher { session.grade }

        session.go(to: 1)
        await settle()
        #expect(current.value == 1 && !canStep.value)
        let before = current.changes

        session.respond(2, "TRUE")
        await settle()
        #expect(responses.value == [2: "TRUE"] && responses.changes == 1)
        #expect(count.value == 1 && count.changes == 1)
        #expect(isAnswered.value)
        #expect(summary.changes == 1)
        #expect(flagged.changes == 0 && elapsed.changes == 0 && grade.changes == 0)

        // Nothing is new, so nothing is drawn again.
        let responsesBefore = responses.changes
        session.respond(2, "TRUE")
        session.go(to: session.current!)
        await settle()
        #expect(responses.changes == responsesBefore && count.changes == 1)

        session.toggleFlag(3)
        await settle()
        #expect(flagged.value == [3] && flagged.changes == 1 && responses.changes == responsesBefore)

        session.move(by: 1)
        await settle()
        #expect(current.changes > before && canStep.value)
        #expect(session.markers(in: session.unit).map(\.id) == session.numbers)
    }

    @Test func optionsAreMovedLikeInTheExam() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let run = try await fixture.practice.exercise(unitID: "sample-r2")
        defer { run.close() }
        let session = run.session
        let group = session.unit.groups[0]
        #expect(session.isInPassage(group))
        #expect(session.headingGap(above: 0, in: session.unit)?.number == 14)

        let picked = Watcher { session.picked }, isPicked = Watcher { session.isPicked("ii", in: group) }
        session.tapOption("ii", in: group)
        await settle()
        #expect(picked.value == OptionPayload(groupId: group.id, label: "ii", source: nil) && isPicked.value)
        session.tapGap(14)
        await settle()
        #expect(session.responses == [14: "ii"] && picked.value == nil && !isPicked.value)

        #expect(session.place(OptionPayload(groupId: group.id, label: "ii", source: 14), at: 15))
        #expect(session.responses == [15: "ii"])
        #expect(!session.place(OptionPayload(groupId: "another", label: "ii", source: nil), at: 16))
        session.returnOption(OptionPayload(groupId: group.id, label: "ii", source: 15), to: group)
        #expect(session.responses.isEmpty)
        session.place("i", at: 16)
        #expect(session.isAnswered(16) && session.answeredCount(in: session.unit) == 1)
    }

    @Test func choicesFollowTheirLimits() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let run = try await fixture.practice.exercise(unitID: "sample-r3")
        defer { run.close() }
        let session = run.session
        let group = session.unit.groups[1]
        let chosen = Watcher { session.chosenLabels(in: group) }, canToggle = Watcher { session.canToggle("C", in: group) }
        #expect(canToggle.value)
        session.toggle("A", in: group)
        session.toggle("B", in: group)
        await settle()
        #expect(chosen.value == ["A", "B"] && !canToggle.value)
        session.toggle("B", in: group)
        session.toggle("C", in: group)
        await settle()
        #expect(chosen.value == ["A", "C"])
        run.submit()
        #expect(session.mark("A", for: 29) == .correct && session.isReview)
    }

    /// The end of a run changes the session, the notes, the lists of records and those of the library, in one step.
    @Test func submittingReachesEverything() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let store = fixture.store
        let run = try await fixture.practice.exercise(unitID: "sample-r1")
        let grade = Watcher { run.session.grade }, attempts = Watcher { store.attempts }, history = Watcher { store.history(in: fixture.content) }
        let mistakes = Watcher { store.mistakes }, open = Watcher { store.openMistakeCount }, essays = Watcher { store.essays }
        let groups = Watcher { store.mistakeGroups(in: fixture.content, subject: .reading, includesMastered: false) }
        let status = Watcher { fixture.library.rows(of: .reading, in: fixture.content, store: store).rows.first { $0.id == "sample-r1" }?.status }
        #expect(status.value == .new)

        for question in run.session.unit.groups.flatMap(\.questions) where question.number != 5 { run.session.respond(question.number, question.answers[0]) }
        run.session.respond(5, "wood")
        await settle()
        #expect(attempts.value.count == 1 && status.value == .inProgress)
        #expect(mistakes.changes == 0 && grade.changes == 0)

        run.submit()
        await settle()
        #expect(grade.value?.results == [1: true, 2: true, 3: true, 4: true, 5: false] && grade.changes == 1)
        #expect(mistakes.value.map(\.number) == [5] && mistakes.changes == 1)
        #expect(open.value == 1 && groups.value.map(\.unit.id) == ["sample-r1"])
        #expect(history.value.count == 1 && !history.value[0].isEssay)
        #expect(status.value == .done)
        #expect(essays.changes == 0)
        #expect(run.isSaved && run.canRetake && !run.asksBeforeLeaving)

        let mistake = mistakes.value[0]
        store.setMastered(mistake, true)
        await settle()
        #expect(open.value == 0 && groups.value.isEmpty && mistakes.value[0].masteredAt != nil)
        run.close()

        // It opens as a review.
        let review = try await fixture.practice.exercise(unitID: "sample-r1")
        #expect(review.session.isReview && review.session.responses[5] == "wood")
        review.locate(review.session.question(1)!)
        #expect(review.session.evidence != nil)
        review.close()

        store.deleteAttempt(attempts.value[0].id)
        await settle()
        #expect(attempts.value.isEmpty && history.value.isEmpty && status.value == .new)
    }

    @Test func notesAppearInTheirPanel() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let store = fixture.store
        let run = try await fixture.practice.exercise(unitID: "sample-r1")
        defer { run.close() }
        let list = Watcher { store.annotations(unitID: "sample-r1") }, other = Watcher { store.annotations(unitID: "sample-r2") }, items = Watcher { run.notes.items }

        let text = "Bees live here"
        let id = try #require(store.annotate(unitID: "sample-r1", anchor: paragraphAnchor(index: 0), range: TextSpan(NSRange(location: 0, length: 4)), in: text, note: "Insects"))
        await settle()
        #expect(list.value.map(\.quote) == ["Bees"] && items.value.map(\.id) == [id])
        #expect(other.value.isEmpty)

        run.notes.open(id)
        #expect(run.notes.isPresented && run.notes.requested == id)
        run.notes.focused()
        #expect(run.notes.requested == nil)
        run.notes.write("Bees are insects", to: id)
        await settle()
        #expect(list.value[0].note == "Bees are insects" && items.value[0].annotation.note == "Bees are insects")
        run.notes.delete(id)
        await settle()
        #expect(list.value.isEmpty && items.value.isEmpty)
        run.notes.isPresented = false
        #expect(!run.notes.isPresented)
    }

    @Test func theClockCountsUntilItIsStopped() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let run = try await fixture.practice.practice(unitID: "sample-r1")
        defer { run.close() }
        #expect(!run.isWaiting(in: .native) && run.isWaiting(in: .computer) == false)
        run.start()
        let clock = Task { await run.runClock() }
        try await wait("the time doesn't change") { run.session.elapsed > 0 }
        clock.cancel()
        await clock.value
        let elapsed = run.session.elapsed
        try await Task.sleep(for: .seconds(1.2))
        #expect(run.session.elapsed == elapsed)
        run.discard()
        run.close()
        #expect(fixture.store.attempts.isEmpty)
    }

    // MARK: Listening

    @Test func theRecordingIsFollowed() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let run = try await fixture.practice.exercise(unitID: "sample-l1")
        defer { run.close() }
        let audio = try #require(run.audio)
        let output = try #require(fixture.sounds.outputs.first)
        let sentences = run.transcripts["sample-l1"]!.segments.flatMap(\.sentences)
        let isPlaying = Watcher { audio.isPlaying }, time = Watcher { audio.currentTime }, sentence = Watcher { run.currentSentence }

        #expect(run.isWaiting(in: .computer))
        run.play()
        await settle()
        #expect(isPlaying.value && output.isPlaying && !run.isWaiting(in: .computer))

        output.setPosition(seconds: Double(sentences[1].start) / 1000 + 0.01)
        try await wait("the time doesn't change") { time.value > 0 }
        try await wait { sentence.value == sentences[1].index }
        let changes = sentence.changes
        output.advance(by: 0.05)
        let shown = time.value
        try await wait { time.value > shown }
        await settle()
        #expect(sentence.changes == changes, "the views of the text would be drawn 30 times a second")

        audio.rate = 1.5
        #expect(audio.rate == 1.5)
        audio.pause()
        await settle()
        #expect(!isPlaying.value && !output.isPlaying)
        audio.seek(to: 2)
        audio.skip(by: 1)
        #expect(audio.currentTime == 3)
        audio.play()
        output.finish()
        try await wait { !audio.isPlaying }
        #expect(audio.currentTime == audio.duration)

        output.reports.failed("No sound")
        try await wait { audio.error == "No sound" }
    }

    /// The last track of a mock exam submits it. This comes from the player, not from a call of the interface.
    @Test func theEndOfTheRecordingSubmitsAMockExam() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let units = try #require(fixture.practice.drawPaper(.listening))
        #expect(units.count == paperPartCount(subject: .listening))
        #expect(fixture.practice.paths(for: .mock(subject: .listening, unitIds: units))?.isEmpty == false)
        #expect(fixture.practice.paths(for: .resume(attemptId: UUID())) == nil)
        #expect(fixture.practice.paperChoices(.listening, part: 1).map(\.id).contains(units[0]))
        let run = try await fixture.practice.mock(.listening, unitIDs: units)
        defer { run.close() }
        let attempts = Watcher { fixture.store.attempts }
        run.start()
        #expect(run.isLiveMock && run.isListening && run.asksBeforeLeaving && !run.canControlAudio(in: .native))
        run.session.respond(1, "Friday")
        run.session.show(unit: 2)
        #expect(run.session.unitIndex == 2)

        let audio = try #require(run.audio)
        for _ in 0..<20 where !run.session.isReview {
            let track = audio.trackIndex
            let playing = fixture.sounds.outputs.first(where: \.isPlaying)
            try #require(playing).finish()
            try await wait { audio.trackIndex != track || run.session.isReview || !audio.isPlaying }
            guard audio.isPlaying else { break }
        }
        // After the recording there is time to check the answers.
        if !run.session.isReview { run.submit() }
        await settle()
        #expect(run.session.grade?.results[1] == true && !run.isLiveMock)
        #expect(attempts.value.first?.submittedAt != nil && attempts.value.first?.isMock == true)
    }

    // MARK: Ends

    @Test func closingFreesEverything() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        weak var run: ExamRun?, audio: AudioPlayer?, core: CoreExamRun?, session: CoreExamSession?
        do {
            let opened = try await fixture.practice.exercise(unitID: "sample-l1")
            opened.play()
            (run, audio, core, session) = (opened, opened.audio, opened.core, opened.session.core)
            #expect(fixture.sounds.openCount == 1)
            opened.close()
        }
        // The task that follows the sound may be just about to end.
        try await wait { run == nil && audio == nil && core == nil && session == nil }
        #expect(fixture.sounds.outputs.isEmpty)
        fixture.database.group.sync()
        #expect(fixture.database.group.count == 1)

        // Also when a screen forgets to close it.
        do { run = try await fixture.practice.exercise(unitID: "sample-l1") }
        try await wait { run == nil }
        try await wait { fixture.sounds.outputs.isEmpty }
    }

    @Test func aCancelledTaskOpensNothing() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let practice = fixture.practice
        let task = Task { try await practice.exercise(unitID: "sample-l1") }
        task.cancel()
        await #expect(throws: CancellationError.self) { try await task.value }
        try await wait { fixture.sounds.outputs.isEmpty }
        #expect(fixture.store.attempts.isEmpty)
    }
}
