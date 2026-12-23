import Foundation
import Testing
@testable import IELTSPackKit

/// The C# version of this library reads the same files, so both sides stay alike.
///
/// To add a case, write its input into the file and run the tests once with UPDATE_VECTORS=1, which fills in the result. Then check it.
@Suite struct VectorTests {
    private static let folder = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("Vectors")

    private func check<Case: Codable & Equatable>(_ name: String, _ complete: (Case) throws -> Case) throws {
        let url = Self.folder.appendingPathComponent(name + ".json")
        let cases = try JSONDecoder().decode([Case].self, from: Data(contentsOf: url))
        let actual = try cases.map(complete)
        #expect(!cases.isEmpty)
        guard ProcessInfo.processInfo.environment["UPDATE_VECTORS"] != nil else {
            for (actual, expected) in zip(actual, cases) { #expect(actual == expected) }
            return
        }
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let lines = try actual.map { String(decoding: try encoder.encode($0), as: UTF8.self) }
        try Data("[\n\(lines.joined(separator: ",\n"))\n]\n".utf8).write(to: url)
    }

    private struct Answer: Codable, Equatable {
        var response: String
        var accepted: [String]
        var normalized: String?
        var isCorrect: Bool?
    }

    @Test func answers() throws {
        try check("answers") { (answer: Answer) in
            var answer = answer
            answer.normalized = AnswerMatcher.normalize(answer.response)
            answer.isCorrect = AnswerMatcher.matches(answer.response, accepted: answer.accepted)
            return answer
        }
    }

    private struct Band: Codable, Equatable {
        var subject: Subject
        var total: Int
        /// For 0, 1, 2… correct answers; -1 without an estimate.
        var bands: [Double]?
    }

    @Test func bands() throws {
        try check("bands") { (band: Band) in
            var band = band
            band.bands = (0...band.total).map { BandScale.estimate(band.subject, correct: $0, total: band.total) ?? -1 }
            return band
        }
    }

    private struct Words: Codable, Equatable {
        var text: String
        var count: Int?
    }

    @Test func words() throws {
        try check("words") { (words: Words) in Words(text: words.text, count: WordCounter.count(words.text)) }
    }

    private struct DictationCase: Codable, Equatable {
        var input: String
        var reference: String
        /// Only the numbers: often several alignments are equally short, and releases of Swift choose different ones.
        var missed: Int?
        var extra: Int?
    }

    @Test func dictation() throws {
        try check("dictation") { (dictation: DictationCase) in
            var dictation = dictation
            let result = Dictation.compare(dictation.input, with: dictation.reference)
            dictation.missed = result.count { $0.state == .missed }
            dictation.extra = result.count { $0.state == .extra }
            return dictation
        }
    }

    private struct Version: Codable, Equatable {
        var version: String
        var other: String
        /// "<", "=" or ">"; empty when one of them is not a version.
        var order: String?
    }

    @Test func versions() throws {
        try check("versions") { (version: Version) in
            var version = version
            guard let first = SemanticVersion(version.version), let second = SemanticVersion(version.other) else {
                version.order = ""
                return version
            }
            version.order = first < second ? "<" : first == second ? "=" : ">"
            return version
        }
    }

    private struct Notes: Codable, Equatable {
        var body: String
        var changes: String?
    }

    @Test func releaseNotes() throws {
        try check("releaseNotes") { (notes: Notes) in
            var notes = notes
            let body = String(decoding: try JSONEncoder().encode(notes.body), as: UTF8.self)
            let release = Data(#"{"tag_name":"v1.0.0","body":\#(body),"draft":false,"prerelease":false,"assets":[]}"#.utf8)
            notes.changes = try JSONDecoder().decode(AppRelease.self, from: release).changes
            return notes
        }
    }

    private struct Order: Codable, Equatable {
        struct Position: Codable, Equatable {
            var anchor: String
            var location: Int
        }

        /// Null for a writing task.
        var unit: ExamUnit?
        var positions: [Position]
        var sorted: [Position]?
    }

    @Test func readingOrder() throws {
        try check("readingOrder") { (order: Order) in
            var order = order
            let reading = ReadingOrder(order.unit)
            order.sorted = order.positions.sorted { reading.precedes(($0.anchor, $0.location), ($1.anchor, $1.location)) }
            return order
        }
    }
}
