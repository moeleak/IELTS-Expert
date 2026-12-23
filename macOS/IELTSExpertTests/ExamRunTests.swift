import Foundation
import IELTSPackKit
import SwiftData
import Testing
@testable import IELTSExpert

/// What opening, leaving and submitting a practice does to the records.
@MainActor @Suite struct ExamRunTests {
    private let directory = URL.temporaryDirectory.appending(path: "ExamRunTests-\(UUID().uuidString)", directoryHint: .isDirectory)

    /// A pack with two reading exercises of two questions each. The right answers are "wine" and "tea".
    private func makeContent() async throws -> LibraryContent {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let url = directory.appending(path: "test.ieltspack")
        let units = ["r1", "r2"].map { id in
            let questions = [(1, "wine"), (2, "tea")].map {
                Question(id: "\(id)-\($0)", number: $0, prompt: [], options: [], answers: [$1], explanations: [], evidence: nil, paragraph: nil)
            }
            let group = QuestionGroup(id: "\(id)-g", range: "1–2", instructions: [], title: nil, subtitle: nil, body: .singleChoice(judgement: false), questions: questions)
            return ExamUnit(id: id, subject: .reading, title: "Title of \(id)", titleZh: nil, part: 1, instructions: [], passage: nil, audio: nil, groups: [group])
        }
        let exams = units.map {
            ExamSummary(id: $0.id, subject: .reading, title: $0.title, titleZh: nil, part: 1, questionCount: 2, kinds: [.singleChoice], averageAccuracy: nil, media: [])
        }
        let writer = try PackWriter(destination: url)
        for unit in units { try writer.add(JSONEncoder().encode(unit), path: PackPath.exam(unit.id), kind: .json) }
        writer.beginTail()
        let catalog = Catalog(albums: [], exams: exams, writing: [], spelling: [], recall: [], introAudio: nil, outroAudio: nil)
        try writer.add(JSONEncoder().encode(catalog), path: PackPath.catalog, kind: .json)
        try writer.add(JSONEncoder().encode(PackManifest(packID: "test", contentVersion: "1", title: "Test", createdAt: "2026-12-22", counts: .init())), path: PackPath.manifest, kind: .json)
        _ = try writer.finish()
        return try await LibraryContent(reader: PackReader(contentsOf: url))
    }

    @Test func submittedExerciseOpensAsReviewUntilItIsRetaken() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let content = try await makeContent()
        let container = try RecordStore.makeInMemoryContainer()
        let store = RecordStore(context: container.mainContext, packID: content.packID)
        func exercise(_ id: String = "r1") async throws -> ExamRun { try await ExamRun.exercise(unitID: id, content: content, store: store) }
        func practice() async throws -> ExamRun { try await ExamRun.practice(unitID: "r1", content: content, store: store) }
        func attempts() throws -> Int { try container.mainContext.fetchCount(FetchDescriptor<Attempt>()) }

        // The first attempt is continued until it is submitted.
        var run = try await exercise()
        #expect(!run.session.isReview)
        run.close()
        #expect(try attempts() == 0, "nothing was answered")
        run = try await exercise()
        run.session.respond(1, "wine")
        run.close()
        run = try await exercise()
        #expect(!run.session.isReview && run.session.responses == [1: "wine"])
        run.session.respond(2, "milk")
        run.submit()
        run.close()

        // Then it is a review, however often it is opened. Other exercises don't change that.
        for _ in 0..<2 {
            run = try await exercise()
            #expect(run.session.isReview && run.showsScore)
            #expect(run.session.grade?.correct == 1 && run.session.responses == [1: "wine", 2: "milk"])
            run.close()
        }
        #expect(try await !exercise("r2").session.isReview)
        #expect(try attempts() == 1)

        // Doing it again starts without answers. Leaving without any still shows the review.
        run = try await practice()
        #expect(!run.session.isReview && run.session.responses.isEmpty)
        run.close()
        #expect(try await exercise().session.isReview)

        // The same goes for an answer or a flag that was removed again.
        run = try await practice()
        run.session.respond(1, "water")
        run.save()
        run.session.respond(1, nil)
        run.session.toggleFlag(2)
        run.save()
        #expect(try attempts() == 2)
        run.session.toggleFlag(2)
        run.save()
        run.close()
        // The app can close after the screen.
        run.close()
        #expect(try attempts() == 1)
        #expect(try await exercise().session.isReview)

        // With an answer it is continued, and once submitted it is the one to review.
        run = try await practice()
        run.session.respond(1, "wine")
        run.session.respond(2, "tea")
        run.close()
        run = try await exercise()
        #expect(!run.session.isReview && run.session.responses == [1: "wine", 2: "tea"])
        run.submit()
        run.close()
        run = try await exercise()
        #expect(run.session.isReview && run.session.grade?.correct == 2)
        #expect(try attempts() == 2)

        // A record without answers, as the first version left them, doesn't hide the review.
        container.mainContext.insert(Attempt(packID: content.packID, subject: .reading, isMock: false, title: "", unitIDs: ["r1"], total: 2))
        store.save()
        #expect(try await exercise().session.isReview)
        #expect(try attempts() == 2)
    }

    /// Submitted mock exams are only reviewed from the history.
    @Test func mockExamsAreNotReviewedInTheLibrary() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let content = try await makeContent()
        let container = try RecordStore.makeInMemoryContainer()
        let store = RecordStore(context: container.mainContext, packID: content.packID)
        let mock = try await ExamRun.mock(.reading, unitIDs: ["r1"], content: content, store: store)
        mock.save(force: true)
        // A mock exam is kept even without answers.
        mock.close()
        #expect(try container.mainContext.fetchCount(FetchDescriptor<Attempt>()) == 1)
        mock.submit()
        #expect(store.submittedPractice(unitID: "r1") == nil)
        #expect(try await !ExamRun.exercise(unitID: "r1", content: content, store: store).session.isReview)
    }
}
