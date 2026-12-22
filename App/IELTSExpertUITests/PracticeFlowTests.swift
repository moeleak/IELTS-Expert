import IELTSPackKit
import XCTest

/// 走通主要流程，答案直接从题库包读取。路径由 `make test-ui` 通过 PACK_PATH 传入，没有时跳过。
@MainActor
final class PracticeFlowTests: XCTestCase {
    private var app = XCUIApplication()
    private var reader: PackReader!
    private var catalog: Catalog!
    private var support: URL!

    override func setUp() async throws {
        continueAfterFailure = false
        guard let path = ProcessInfo.processInfo.environment["PACK_PATH"], !path.isEmpty else { throw XCTSkip("没有设置 PACK_PATH") }
        reader = try await PackReader(contentsOf: URL(fileURLWithPath: path))
        catalog = try await reader.catalog()
        support = FileManager.default.temporaryDirectory.appendingPathComponent("IELTSExpertUITests-\(UUID().uuidString)", isDirectory: true)
        launch()
    }

    override func tearDown() async throws {
        app.terminate()
        if let support { try? FileManager.default.removeItem(at: support) }
    }

    private func launch(dark: Bool = false) {
        app.launchArguments = [
            "-PackPath", ProcessInfo.processInfo.environment["PACK_PATH"] ?? "", "-SupportDirectory", support.path,
            "-AutomaticUpdateChecks", "NO", "-ApplePersistenceIgnoreState", "YES", "-NSQuitAlwaysKeepsWindows", "NO",
        ] + (dark ? ["-ForceDarkMode", "YES"] : [])
        app.launch()
        XCTAssert(element("sidebar-listening").waitForExistence(timeout: 20))
    }

    // MARK: 流程

    func testReadingFromAnswerToReview() async throws {
        try await answerAndReview(.reading, section: "sidebar-reading", evidence: "passage")
    }

    func testListeningFromAnswerToReview() async throws {
        try await answerAndReview(.listening, section: "sidebar-listening", evidence: "transcript")
    }

    /// 做一套全是选择或填空的题，故意答错一题，核对得分、定位原文，重启后记录仍在。
    private func answerAndReview(_ subject: Subject, section: String, evidence: String) async throws {
        let unit = try await unit(subject) { unit in
            unit.groups.allSatisfy { [.completion, .judgement, .singleChoice].contains($0.kind) } && unit.questions.allSatisfy { $0.evidence != nil }
        }
        open(unit, in: section)
        if subject == .listening {
            element("play-pause").click()
            element("play-pause").click()
        }
        let wrong = try XCTUnwrap(unit.questions.last).number
        for group in unit.groups {
            for question in group.questions {
                try answer(question, in: group, wrongly: question.number == wrong)
            }
        }
        submit()
        XCTAssert(element("score").waitForExistence(timeout: 5))
        let total = unit.questions.count
        XCTAssertEqual(element("score").value as? String ?? element("score").label, "\(total - 1) / \(total)")
        capture("复盘-\(subject.rawValue)")

        element("number-\(wrong)").click()
        element("locate").click()
        XCTAssert(element(evidence).exists)
        capture("定位原文-\(subject.rawValue)")
        element("close-activity").click()

        app.terminate()
        launch()
        element(section).click()
        search(unit.title)
        XCTAssert(window.staticTexts["\(total - 1)/\(total)"].waitForExistence(timeout: 5))
    }

    /// 每种题型各打开一套并作答一题。
    func testEveryQuestionKindCanBeAnswered() async throws {
        for kind in QuestionKind.allCases {
            let subject: Subject = [.judgement, .headings, .paragraphLocating].contains(kind) ? .reading : .listening
            let unit = try await unit(subject) { $0.groups.contains { $0.kind == kind } }
            let group = try XCTUnwrap(unit.groups.first { $0.kind == kind })
            open(unit, in: "sidebar-\(subject.rawValue)")
            let question = group.questions[0]
            element("number-\(question.number)").click()
            try answer(question, in: group, wrongly: false)
            XCTAssertEqual(element("number-\(question.number)").value as? String, "已答", "\(kind)")
            capture("题型-\(kind.rawValue)")
            element("close-activity").click()
            XCTAssert(element("sidebar-listening").waitForExistence(timeout: 5))
        }
    }

    func testEverySectionOpensInBothAppearances() {
        for dark in [false, true] {
            app.terminate()
            launch(dark: dark)
            for section in ["listening", "reading", "writing", "intensive", "spelling", "recall", "mock", "history", "mistakes"] {
                element("sidebar-\(section)").click()
                capture("\(dark ? "深色" : "浅色")-\(section)")
            }
        }
    }

    func testTrainingModules() async throws {
        let listening = try XCTUnwrap(catalog.exams.first { $0.subject == .listening })
        open(id: listening.id, title: listening.title, in: "sidebar-intensive")
        XCTAssert(element("play-pause").waitForExistence(timeout: 10))
        element("play-pause").click()
        capture("精听")
        element("dictation").click()
        XCTAssert(element("dictation-field").waitForExistence(timeout: 5))
        capture("听写")
        element("close-activity").click()

        let spelling = try await reader.spelling(catalog.spelling[0].id)
        open(id: spelling.id, title: spelling.title, in: "sidebar-spelling")
        XCTAssert(element("spelling-field").waitForExistence(timeout: 10))
        element("spelling-field").typeText(spelling.items[0].answers[0] + "\r")
        XCTAssert(window.staticTexts["正确"].waitForExistence(timeout: 3))
        capture("拼写")
        element("close-activity").click()

        let writing = catalog.writing[0]
        open(id: writing.id, title: writing.title, in: "sidebar-writing")
        XCTAssert(element("essay").waitForExistence(timeout: 10))
        element("essay").click()
        element("essay").typeText("The diagrams show how a solar panel works.")
        XCTAssert(window.staticTexts["8 / 150 词"].waitForExistence(timeout: 3))
        capture("写作")
        element("close-activity").click()

        let recall = catalog.recall[0]
        open(id: recall.id, title: recall.title, in: "sidebar-recall")
        XCTAssert(element("close-activity").waitForExistence(timeout: 10))
        capture("机经")
    }

    func testMockExamKeepsRunningAndCanBeLeft() {
        element("sidebar-mock").click()
        element("start-listening").click()
        XCTAssert(element("mock-audio").waitForExistence(timeout: 30))
        XCTAssertFalse(element("play-pause").exists, "模考不能控制播放")
        XCTAssert(element("part-2").exists)
        capture("听力模考")
        element("close-activity").click()
        window.sheets.buttons["保存并离开"].firstMatch.click()
        element("sidebar-history").click()
        XCTAssert(window.staticTexts["未交卷"].waitForExistence(timeout: 5))
    }

    // MARK: 操作

    /// 只在窗口内查找。从 app 开始会遍历菜单栏，系统准备苹果菜单的图标时可能卡住很久。
    private var window: XCUIElement { app.children(matching: .window).firstMatch }

    private func unit(_ subject: Subject, where matches: (ExamUnit) -> Bool) async throws -> ExamUnit {
        for summary in catalog.exams where summary.subject == subject {
            let unit = try await reader.exam(summary.id)
            if matches(unit) { return unit }
        }
        throw XCTSkip("题库中没有符合条件的题目")
    }

    private func open(_ unit: ExamUnit, in section: String) {
        open(id: unit.id, title: unit.title, in: section)
        XCTAssert(element("questions").waitForExistence(timeout: 20))
    }

    private func open(id: String, title: String, in section: String) {
        element(section).click()
        search(title)
        let row = element("unit-\(id)")
        XCTAssert(row.waitForExistence(timeout: 5), title)
        row.doubleClick()
    }

    private func search(_ title: String) {
        let field = window.searchFields.firstMatch
        XCTAssert(field.waitForExistence(timeout: 5))
        field.click()
        field.typeKey("a", modifierFlags: .command)
        field.typeText(title)
    }

    private func answer(_ question: Question, in group: QuestionGroup, wrongly: Bool) throws {
        switch group.body {
        case .completion:
            let field = element("blank-\(question.number)")
            field.click()
            field.typeText(wrongly ? "zzz" : question.answers[0])
        case .singleChoice:
            let label = wrongly ? question.options.first { !question.answers.contains($0.label) }?.label : question.answers[0]
            element("option-\(question.number)-\(try XCTUnwrap(label))").click()
        case .multiChoice, .labelling:
            element("option-\(question.number)-\(question.answers[0])").click()
        case .matching(let matching):
            let slot = element("slot-\(question.number)")
            slot.click()
            let option = try XCTUnwrap(matching.options.first { $0.label == question.answers[0] })
            let title = option.text.isEmpty || option.text == option.label ? option.label : "\(option.label)  \(option.text)"
            slot.menuItems[title].firstMatch.click()
        }
    }

    private func submit() {
        element("submit").click()
        let confirm = window.sheets.buttons["交卷"].firstMatch
        XCTAssert(confirm.waitForExistence(timeout: 5))
        confirm.click()
    }

    private func element(_ identifier: String) -> XCUIElement {
        window.descendants(matching: .any).matching(identifier: identifier).firstMatch
    }

    private func capture(_ name: String) {
        let attachment = XCTAttachment(screenshot: window.screenshot())
        attachment.name = name
        attachment.lifetime = .keepAlways
        add(attachment)
    }
}
