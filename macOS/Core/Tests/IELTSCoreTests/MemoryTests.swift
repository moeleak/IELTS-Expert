#if os(Linux)
import Foundation
import Testing
@testable import IELTSCore

/// Somebody may work through hundreds of exercises without closing the app.
struct MemoryTests {
    @Test func openingAndClosingManyExercisesKeepsNothing() async throws {
        let fixture = try await Fixture()
        defer { fixture.close() }
        let units = fixture.content.catalog.exams.map(\.id)
        let task = try #require(fixture.content.catalog.writing.first?.id), words = try #require(fixture.content.catalog.spelling.first?.id)

        func round() async throws {
            for id in units {
                let run = try await fixture.practice.exercise(unitID: id)
                run.play()
                run.session.respond(run.session.numbers[0], "A")
                run.discard()
                run.close()
            }
            let writing = try await fixture.practice.writing(unitIDs: [task], isMock: false)
            writing.discard()
            writing.close()
            let intensive = try await fixture.practice.intensive(unitID: "sample-l1")
            intensive.play(intensive.sentences[0])
            intensive.close()
            let spelling = try await fixture.practice.spelling(unitID: words)
            await spelling.play(spelling.audioPaths.first)
            spelling.close()
        }

        for _ in 0..<20 { try await round() }
        let before = residentMegabytes()
        for _ in 0..<60 { try await round() }
        let growth = residentMegabytes() - before
        #expect(growth < 8, "600 exercises left \(growth) MB behind")
        #expect(fixture.sounds.openCount == 0)
        fixture.database.group.sync()
        #expect(fixture.database.group.count == 1)
    }

    private func residentMegabytes() -> Double {
        let fields = (try? String(contentsOfFile: "/proc/self/statm", encoding: .utf8))?.split(separator: " ") ?? []
        return Double(fields[1])! * Double(sysconf(Int32(_SC_PAGESIZE))) / 1_048_576
    }
}
#endif
