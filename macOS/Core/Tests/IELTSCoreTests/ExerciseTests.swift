import Foundation
import Testing
@testable import IELTSCore

/// Writing, dictation and spelling.
struct ExerciseTests {
    @Test func writingIsCountedAndSaved() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let id = try #require(fixture.content.catalog.writing.first?.id)
        let run = try await fixture.practice.writing(unitIDs: [id], isMock: false)
        let texts = Watcher { run.texts }, words = Watcher { run.wordCounts }, index = Watcher { run.index }, essays = Watcher { fixture.store.essays }
        #expect(run.task.id == id && !run.canSubmit)

        run.texts[0] = "Three short words"
        await settle()
        #expect(texts.value == ["Three short words"] && texts.changes == 1 && words.value == [3] && run.wordCount == 3)
        run.texts[0] = "Three short words"
        await settle()
        #expect(texts.changes == 1 && index.changes == 0)
        run.save()
        await settle()
        #expect(essays.value.map(\.text) == ["Three short words"] && essays.value[0].submittedAt == nil)

        run.submit()
        #expect(run.isSubmitted && run.isSaved)
        run.startNewDraft(keepingText: true)
        #expect(!run.isSubmitted && run.texts == ["Three short words"])
        run.texts[0] += " more"
        run.close()
        await settle()
        #expect(essays.value.count == 2)
        #expect(fixture.store.essay(essays.value[0].id)?.text == "Three short words more")

        // The draft goes on.
        let again = try await fixture.practice.writing(unitIDs: [id], isMock: false)
        #expect(again.texts == ["Three short words more"])
        again.discard()
        again.close()
        #expect(fixture.store.essays.count == 1)
        fixture.store.deleteEssay(fixture.store.essays[0].id)
        #expect(fixture.store.essays.isEmpty)
        #expect(fixture.store.history(in: fixture.content).isEmpty)
    }

    @Test func aWritingMockHasTwoTasks() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let ids = try #require(fixture.practice.drawPaper(.writing))
        let run = try await fixture.practice.writing(unitIDs: ids, isMock: true)
        defer { run.close() }
        #expect(run.isMock && run.tasks.map(\.id) == ids && run.texts == ["", ""] && run.remaining == run.limit)
        run.index = 1
        run.texts[1] = "Second"
        #expect(run.index == 1 && run.texts == ["", "Second"] && run.wordCounts == [0, 1])
        let clock = Task { await run.runClock() }
        try await wait("the time doesn't change") { run.elapsed > 0 }
        clock.cancel()
        #expect(run.remaining < run.limit)
    }

    @Test func dictationComparesSentences() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let run = try await fixture.practice.intensive(unitID: "sample-l1")
        let output = try #require(fixture.sounds.outputs.first)
        let current = Watcher { run.current }, results = Watcher { run.results }, inputs = Watcher { run.inputs }, isPlaying = Watcher { run.audio.isPlaying }
        let sentence = run.sentences[1]
        run.play(sentence)
        await settle()
        #expect(current.value == sentence.index && isPlaying.value && output.isPlaying)
        run.toggle()
        #expect(!output.isPlaying)

        run.isLooping = true
        #expect(run.isLooping && !run.isDictating)
        run.isDictating = true
        #expect(run.isDictating && !run.isLooping)
        run.type(sentence.text, for: sentence)
        await settle()
        #expect(inputs.value == [sentence.index: sentence.text] && inputs.changes == 1 && results.changes == 0)
        run.check(sentence)
        await settle()
        let states = results.value[sentence.index]?.map(\.state) ?? []
        #expect(Set(states) == [.correct])
        run.retry(sentence)
        await settle()
        #expect(results.value.isEmpty)
        run.move(by: 1)
        #expect(run.current == run.sentences[2].index)
        run.repeatSentence()
        #expect(run.audio.isPlaying)
        run.close()
        #expect(output.isClosed)
    }

    @Test func missedWordsComeAgain() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let id = try #require(fixture.content.catalog.spelling.first?.id)
        let run = try await fixture.practice.spelling(unitID: id)
        let item = Watcher { run.current }, records = Watcher { fixture.store.spelling }
        let hasMistakes = Watcher { fixture.library.rows(of: .spelling, in: fixture.content, store: fixture.store).hasMisspelledWords }
        #expect(!hasMistakes.value && run.total > 0)
        let first = try #require(run.current)

        run.input = "wrong"
        run.confirm()
        await settle()
        #expect(run.feedback == false && item.changes == 0)
        #expect(records.value.map(\.itemId) == [first.id] && hasMistakes.value)

        await run.play(first.wordAudio)
        #expect(run.audioError == nil)
        if first.wordAudio != nil { #expect(fixture.sounds.openCount == 1) }
        run.stop()

        for _ in 0..<(run.total * 4) where run.current != nil {
            if run.feedback == nil { run.input = run.current!.answers[0] }
            run.confirm()
        }
        #expect(run.current == nil && run.finishedCount == run.total && run.firstTryCount == run.total - 1)
        await settle()
        #expect(!hasMistakes.value)
        run.close()
        #expect(fixture.sounds.openCount == 0)
        await #expect(throws: PackError.self) { _ = try await fixture.practice.spelling(unitID: "missing") }
    }

    /// Two screens can ask at once; the later one wins, and the first neither plays nor waits.
    @Test func aCancelledSoundStaysSilent() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let id = try #require(fixture.content.catalog.spelling.first?.id)
        let run = try await fixture.practice.spelling(unitID: id)
        defer { run.close() }
        let path = try #require(run.audioPaths.first)
        let task = Task { await run.play(path) }
        task.cancel()
        await task.value
        let playing = fixture.sounds.outputs.filter(\.isPlaying)
        #expect(playing.isEmpty)
    }

    @Test func otherContentIsRead() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let content = fixture.content
        let recall = try #require(content.catalog.recall.first?.id)
        #expect(try await fixture.practice.recall(unitID: recall) == content.recall(recall))
        #expect(try await content.transcript("sample-l1").segments.isEmpty == false)
        #expect(try await content.exam("sample-r1").id == "sample-r1")
        for path in content.paths(forExam: "sample-l2") { #expect(try await !content.data(at: path).isEmpty) }
        await #expect(throws: PackError.self) { _ = try await content.data(at: "missing.png") }
        do { _ = try await content.data(at: "missing.png") } catch { #expect(error.localizedDescription.contains("missing.png")) }
    }

    @Test func anotherFileOpensByItself() async throws {
        let content = try await LibraryContent(contentsOf: URL(filePath: Fixture.samplePack))
        #expect(content.exams.count == content.catalog.exams.count && !content.exams.isEmpty)
        #expect(content.manifest.packId == content.packID)
        await #expect(throws: PackError.self) { _ = try await LibraryContent(contentsOf: URL(filePath: "/missing.ieltspack")) }
    }
}
