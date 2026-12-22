import Foundation
import IELTSPackKit
import Testing
@testable import ieltspack

@Suite struct HTMLConverterTests {
    private func blocks(_ html: String) -> [Block] {
        var converter = HTMLConverter()
        return converter.blocks(from: html)
    }

    @Test func singleColumnTableBecomesParagraphs() {
        let result = blocks("""
            <table border="0"><tr><td><strong>Fees</strong></td></tr>
            <tr><td>•\u{2002}Cost: £<input placeholder="4"> each<br>per week</td></tr>
            <tr><td style="padding-left: 30px">◦ extra</td></tr></table>
            """)
        #expect(result == [
            .text(.init([.text("Fees", .bold)])),
            .text(.init([.text("Cost: £"), .blank(4), .text(" each"), .lineBreak, .text("per week")], bullet: "•")),
            .text(.init([.text("extra")], indent: 1, bullet: "◦")),
        ])
        #expect(result.blanks == [4])
    }

    @Test func realTableKeepsSpansAndHeaders() throws {
        let result = blocks("""
            <table border="1"><thead><tr><th colspan="2">Tour</th></tr></thead>
            <tbody><tr><td rowspan="2">East</td><td><input placeholder="1"></td></tr><tr><td>West</td></tr></tbody></table>
            """)
        guard case .table(let table)? = result.first else { Issue.record("expected a table"); return }
        #expect(table.bordered)
        #expect(table.rows.map(\.count) == [1, 2, 1])
        #expect(table.rows[0][0].isHeader && table.rows[0][0].columnSpan == 2)
        #expect(table.rows[1][0].rowSpan == 2)
        #expect(table.rows[0][0].blocks == [.text(.init([.text("Tour", .bold)]))])
    }

    @Test func borderedNestedTableBecomesBoxWithItsOwnAlignment() {
        let result = blocks("""
            <table><tr><td style="text-align: center"><div style="border: 1px solid #000"><table style="text-align: left"><tr><td>Impact on <input placeholder="26"></td></tr></table></div></td></tr>
            <tr><td style="text-align: center">↓</td></tr></table>
            """)
        #expect(result == [.box([.text(.init([.text("Impact on "), .blank(26)]))]), .text(.init([.text("↓")], centered: true))])
    }

    @Test func flexRowStaysOnOneLine() {
        #expect(blocks(#"<div style="display: flex"><div style="font-weight: bold">20</div> <div>It is good. <input placeholder="20"></div></div>"#)
            == [.text(.init([.text("20 ", .bold), .text("It is good. "), .blank(20)]))])
    }

    @Test func documentShellEntitiesAndLooseMarkup() {
        #expect(blocks("<!DOCTYPE html><html><head><title>模式二</title><style>td{}</style></head><body><!-- x --><p>a &lt; b &amp; c&nbsp;&#8217;s 3 < 5</p></body></html>")
            == [.text(.init([.text("a < b & c ’s 3 < 5")]))])
        #expect(blocks("<table><tr><td>one<tr><td>two</table>") == [.text(.init([.text("one")])), .text(.init([.text("two")]))])
    }

    @Test func unknownMarkupIsReportedButTextIsKept() {
        var converter = HTMLConverter()
        #expect(converter.inlines(from: "x <blink>y</blink> &bogus;").plainText == "x y &bogus;")
        #expect(converter.unknownTags == ["blink"])
        #expect(converter.unknownEntities == ["bogus"])
    }
}

@Suite struct PassageBuilderTests {
    private func segments(_ paragraphs: [[String]]) -> [RawArticle.Segment] {
        var index = -1
        return paragraphs.map { .init(speaker: nil, sentences: $0.map { index += 1; return .init(index: index, text: $0) }, words: nil) }
    }

    @Test(arguments: [("A First point.", "First point."), ("(A) First point.", "First point."), ("A. First point.", "First point.")])
    func labelStyles(first: String, text: String) {
        let built = PassageBuilder.build(segments: segments([[first], ["B Second."], ["C Third."]]), article: nil, fallbackTitle: "T").passage
        #expect(built.paragraphs.map(\.label) == ["A", "B", "C"])
        #expect(built.paragraphs[0].sentences == [.init(index: 0, text: text)])
    }

    @Test func labelAsItsOwnSentenceOrParagraph() {
        let own = PassageBuilder.build(segments: segments([["A.", "One."], ["B.", "Two."], ["C.", "Three."]]), article: nil, fallbackTitle: "T")
        #expect(own.passage.paragraphs.map(\.sentences) == [[.init(index: 1, text: "One.")], [.init(index: 3, text: "Two.")], [.init(index: 5, text: "Three.")]])

        let sections = PassageBuilder.build(segments: segments([["Section A"], ["One."], ["More."], ["Section B"], ["Two."], ["Section C"], ["Three."]]), article: nil, fallbackTitle: "T")
        #expect(sections.passage.paragraphs.map(\.label) == ["A", nil, "B", "C"])
        #expect(sections.positions == [0, 0, 1, 2, 2, 3, 3])
    }

    @Test func articleBeginningWithAnArticleIsNotALabel() {
        let built = PassageBuilder.build(segments: segments([["A new study began."], ["Between 1990 and 2000."], ["Costs rose."]]), article: nil, fallbackTitle: "T").passage
        #expect(built.paragraphs.allSatisfy { $0.label == nil })
        #expect(built.paragraphs[0].sentences[0].text == "A new study began.")
    }

    @Test func titleIntroAndFootnoteAreRestoredInPlace() {
        let one = "Tea was first grown in the hills of southern China many centuries ago by farmers who sold leaves."
        let two = "Traders carried it west along the river and the drink called green tea became popular in every port city."
        let built = PassageBuilder.build(
            segments: segments([[one], [two]]),
            article: "<div><strong>Green Tea</strong></div><div>&nbsp;</div><div><em>How a leaf conquered everything.</em></div><p>\(one)</p><p>\(two.replacingOccurrences(of: "every", with: "each"))</p><p>*Port: a harbour town.</p>",
            fallbackTitle: "Fallback")
        #expect(built.passage.title == "Green Tea")
        #expect(built.passage.paragraphs.map(\.role) == [.note, .body, .body, .note])
        #expect(built.passage.paragraphs[0].sentences[0].text == "How a leaf conquered everything.")
        #expect(built.positions == [1, 2])
    }
}

@Suite struct RecallParserTests {
    @Test func pairsSentencesWithTranslation() {
        let sections = RecallParser.parse("登录/注册\n机经：Tortoises 乌龟\u{200B}\n这套题为什么是这样的？什么是机经？\n答案句 + 答案词\u{200B}\nOne.\nTwo.\n翻译\n一。\n二。")
        #expect(sections == [.init(title: "答案句", entries: [.init(english: "One.", chinese: "一。"), .init(english: "Two.", chinese: "二。")])])
    }

    @Test func keepsUnevenTranslationSeparate() {
        let sections = RecallParser.parse("答案句+答案词\nOne.\nTwo.\n翻译\n一。")
        #expect(sections.map(\.title) == ["答案句", "翻译"])
    }

    @Test func alternatingSummaryIsPaired() {
        let sections = RecallParser.parse("梗概：Film 电影\nFilm matters.\n电影很重要。\nIt is popular.\n它很受欢迎。")
        #expect(sections.count == 1 && sections[0].entries.count == 2 && sections[0].title == nil)
    }
}

@Suite struct MediaPathTests {
    @Test func shortensAndDropsQuery() throws {
        let resolved = try MediaPath.resolve("https://static.example.com/practice/group/12/group-question-image/34.jpg?x-oss-process=style/thumb")
        #expect(resolved.path == "media/group/12/34.jpg")
        #expect(resolved.source == "practice/group/12/group-question-image/34.jpg")
        #expect(throws: ImportError.self) { try MediaPath.resolve("https://static.example.com/practice/../../../etc/passwd") }
    }
}

@Suite struct AnswerListTests {
    @Test func removesDuplicatesInOrder() {
        #expect(["France", "the France", "France"].removingDuplicates() == ["France", "the France"])
    }
}

@Suite struct SamplePackTests {
    @Test func coversEveryKindAndFormsFullPapers() async throws {
        let file = FileManager.default.temporaryDirectory.appendingPathComponent("sample-\(UUID().uuidString).ieltspack")
        defer { try? FileManager.default.removeItem(at: file) }
        try SampleCommand.write(to: file)
        let reader = try await PackReader(contentsOf: file)
        let catalog = try await reader.catalog()
        #expect(Set(catalog.exams.flatMap(\.kinds)) == Set(QuestionKind.allCases))
        #expect(catalog.exams.filter { $0.subject == .listening }.map(\.part) == [1, 2, 3, 4])
        #expect(catalog.exams.filter { $0.subject == .reading }.map(\.part) == [1, 2, 3])
        for summary in catalog.exams {
            let unit = try await reader.exam(summary.id)
            #expect(Grader.grade(unit.groups, responses: Dictionary(uniqueKeysWithValues: unit.questions.map { ($0.number, $0.answers[0]) })).correct == summary.questionCount)
            for path in summary.media { _ = try await reader.data(at: path) }
        }
    }
}
