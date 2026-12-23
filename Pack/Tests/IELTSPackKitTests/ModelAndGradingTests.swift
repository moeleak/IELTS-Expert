import Foundation
import Testing
@testable import IELTSPackKit

@Suite struct GradingTests {
    @Test(arguments: [
        ("Forest", "forest", true), ("  354   FOREST ", "354 Forest", true), ("november 1st", "1 November|November 1st", true),
        ("children’s", "children's", true), ("1,000", "1000", true), ("1000", "1,000", true), ("12,34", "1234", false),
        ("", "a", false), ("   ", "a", false), ("forests", "forest", false), ("part time", "part-time", false),
    ])
    func matching(response: String, key: String, expected: Bool) {
        #expect(AnswerMatcher.matches(response, accepted: key.split(separator: "|").map(String.init)) == expected)
    }

    private func question(_ number: Int, _ answers: String...) -> Question {
        .init(id: "\(number)", number: number, prompt: [], options: [], answers: answers, explanations: [], evidence: nil, paragraph: nil)
    }

    private func group(_ body: QuestionGroup.Body, _ questions: [Question]) -> QuestionGroup {
        .init(id: UUID().uuidString, range: "", instructions: [], title: nil, subtitle: nil, body: body, questions: questions)
    }

    @Test func multiChoiceIgnoresOrderAndScoresEach() {
        let group = group(.multiChoice(stem: [], options: []), [question(19, "B"), question(20, "E")])
        #expect(Grader.grade([group], responses: [19: "E", 20: "B"]).correct == 2)
        #expect(Grader.grade([group], responses: [19: "E", 20: "A"]).results == [19: false, 20: true])
        #expect(Grader.grade([group], responses: [19: "B", 20: "B"]).correct == 1)
        #expect(Grader.grade([group], responses: [:]).results == [19: false, 20: false])
    }

    @Test func otherQuestionsAreGradedByNumber() {
        let group = group(.singleChoice(judgement: true), [question(1, "A"), question(2, "C")])
        let grade = Grader.grade([group], responses: [1: "A", 2: "A"])
        #expect(grade.correct == 1 && grade.total == 2)
    }

    @Test func bands() {
        #expect(BandScale.estimate(.listening, correct: 40, total: 40) == 9)
        #expect(BandScale.estimate(.listening, correct: 32, total: 40) == 7.5)
        #expect(BandScale.estimate(.reading, correct: 32, total: 40) == 7)
        #expect(BandScale.estimate(.reading, correct: 0, total: 40) == 0)
        #expect(BandScale.estimate(.reading, correct: 13, total: 13) == nil)
        #expect(BandScale.estimate(.writing, correct: 40, total: 40) == nil)
        for subject in [Subject.listening, .reading] {
            let bands = (0...40).compactMap { BandScale.estimate(subject, correct: $0, total: 40) }
            #expect(bands.count == 41 && bands == bands.sorted())
        }
    }
}

@Suite struct ModelCodingTests {
    private func roundTrip<T: Codable & Equatable>(_ value: T) throws -> Bool {
        try JSONDecoder().decode(T.self, from: JSONEncoder().encode(value)) == value
    }

    @Test func everyBodyRoundTrips() throws {
        let content: [Block] = [
            .text(.init([.text("a", [.bold, .italic]), .lineBreak, .blank(3)], centered: true, indent: 2, bullet: "•")),
            .box([.table(.init(bordered: true, rows: [[.init(blocks: [], isHeader: true, columnSpan: 2, rowSpan: 3)]]))]),
        ]
        let options = [Option(label: "A", text: "x")]
        let bodies: [QuestionGroup.Body] = [
            .completion(content: content, image: "media/x.png"), .completion(content: [], image: nil), .singleChoice(judgement: true),
            .multiChoice(stem: [.text("s")], options: options),
            .matching(.init(content: content, options: options, reusable: true, headings: false, image: nil)),
            .labelling(image: nil, options: options), .labelling(image: "media/m.png", options: options),
        ]
        for body in bodies { #expect(try roundTrip(body)) }
        #expect(content.blanks == [3])
        #expect(try roundTrip(Transcript.Word(text: "Hi,", start: 1, end: 20)))
        #expect(String(decoding: try JSONEncoder().encode(Transcript.Word(text: "Hi", start: 1, end: 20)), as: UTF8.self) == #"["Hi",1,20]"#)
    }
}

@Suite struct UpdateTests {
    @Test func versionOrdering() throws {
        let ascending = try ["0.9", "1", "1.0.1", "1.2", "1.9", "v1.10", "2", "2026.12.22", "2027.1.3"].map { try #require(SemanticVersion($0)) }
        #expect(ascending == ascending.sorted())
        #expect(SemanticVersion("1.2") == SemanticVersion("v1.2.0"))
        for bad in ["", "v", "1.", "1..2", "1.2-beta", "abc", "1.-2", "１.2"] { #expect(SemanticVersion(bad) == nil, "\(bad)") }
    }

    @Test func packReleaseOnlyResolvesInsideTheBucket() throws {
        let base = URL(string: "https://bucket.example.com/ielts/")!
        func release(_ file: String) -> PackRelease { .init(packID: "p", version: "2", file: file, size: 1, minimumAppVersion: "1.2") }
        #expect(try release("IELTS-Expert-2.ieltspack").url(in: base).absoluteString == "https://bucket.example.com/ielts/IELTS-Expert-2.ieltspack")
        for bad in ["../x.ieltspack", "https://evil.com/x.ieltspack", "x.dmg", ".ieltspack", "a b.ieltspack", ""] {
            #expect(throws: PackError.self) { try release(bad).url(in: base) }
        }
        #expect(release("x").isNewer(than: "1.9") && !release("x").isNewer(than: "2.0"))
        #expect(release("x").supports(appVersion: "1.10") && !release("x").supports(appVersion: "1.1.9"))
    }

    private func appRelease(tag: String = "v1.10.0", draft: Bool = false, prerelease: Bool = false, url: String = "https://github.com/me/ielts/releases/download/v1.10.0/IELTS-Expert-1.10.0.dmg", offline: String = "IELTS-Expert-Offline-1.10.0.dmg") throws -> AppRelease {
        try JSONDecoder().decode(AppRelease.self, from: Data("""
            {"tag_name":"\(tag)","body":"Notes","draft":\(draft),"prerelease":\(prerelease),"extra":1,
             "assets":[{"name":"IELTS-Expert-1.10.0.dmg","browser_download_url":"\(url)","size":5},
                       {"name":"\(offline)","browser_download_url":"https://github.com/me/ielts/releases/download/v1.10.0/\(offline)","size":5}]}
            """.utf8))
    }

    @Test(arguments: [
        ("## New\r\n\r\n- One\r\n- Two\r\n\r\n## Download\r\n\r\n| a |", "- One\n- Two"), ("## New\n\n- One\n### Detail\ntext", "- One\n### Detail\ntext"),
        ("Just text\n\n## Later", "Just text\n\n## Later"), ("## New", ""), ("", ""),
    ]) func releaseChangesLeaveOutTheInstructions(notes: String, changes: String) throws {
        let body = String(decoding: try JSONEncoder().encode(notes), as: UTF8.self)
        let release = try JSONDecoder().decode(AppRelease.self, from: Data(#"{"tag_name":"v1.0.0","body":\#(body),"draft":false,"prerelease":false,"assets":[]}"#.utf8))
        #expect(release.changes == changes)
    }

    @Test func appReleaseFromGitHub() throws {
        let release = try appRelease()
        #expect(release.isNewer(than: "1.9.0") && !release.isNewer(than: "1.10"))
        #expect(try !appRelease(draft: true).isNewer(than: "1.0") && !appRelease(prerelease: true).isNewer(than: "1.0"))
        #expect(try !appRelease(tag: "nightly").isNewer(than: "1.0"))
        #expect(release.standardInstaller(repository: "Me/ielts") != nil)
        #expect(release.standardInstaller(repository: "other/ielts") == nil)
        #expect(try appRelease(url: "http://github.com/me/ielts/releases/download/a.dmg").standardInstaller(repository: "me/ielts") == nil)
        #expect(try appRelease(url: "https://evil.com/me/ielts/releases/download/a.dmg").standardInstaller(repository: "me/ielts") == nil)
        #expect(release.offlinePage(repository: "me/ielts")?.absoluteString == "https://github.com/me/ielts/releases/tag/v1.10.0")
        #expect(try appRelease(offline: "IELTS-Expert-Offline-1.9.0.dmg").offlinePage(repository: "me/ielts") == nil)
    }
}
