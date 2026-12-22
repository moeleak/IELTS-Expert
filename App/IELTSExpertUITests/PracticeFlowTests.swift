import IELTSPackKit
import XCTest

/// 走通主要流程，答案直接从题库包读取。路径由 `make test-ui` 通过 PACK_PATH 传入，没有时跳过。
@MainActor
final class PracticeFlowTests: XCTestCase {
    private var app = XCUIApplication()
    private var reader: PackReader!
    private var catalog: Catalog!
    private var support: URL!
    /// 做题界面的外观，与 App 中的 `ExamAppearance` 对应。
    private var isComputerStyle = false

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

    private func launch(dark: Bool = false, overridesAppearance: Bool = true) {
        app.launchArguments = [
            "-PackPath", ProcessInfo.processInfo.environment["PACK_PATH"] ?? "", "-SupportDirectory", support.path,
            "-AutomaticUpdateChecks", "NO", "-ApplePersistenceIgnoreState", "YES", "-NSQuitAlwaysKeepsWindows", "NO",
        ] + (dark ? ["-ForceDarkMode", "YES"] : []) + (overridesAppearance ? ["-ExamAppearance", isComputerStyle ? "computer" : "native"] : [])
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
        XCTAssert(element("confirm-submit").waitForExistence(timeout: 5))
        element("confirm-submit").click()
        element("sidebar-history").click()
        XCTAssert(window.staticTexts["未交卷"].waitForExistence(timeout: 5))
    }

    // MARK: 机考界面

    /// 每种题型各打开一套，作答整个题组并截图。
    func testComputerStyleAnswersEveryQuestionKind() async throws {
        relaunchInComputerStyle()
        for kind in QuestionKind.allCases {
            let subject: Subject = [.judgement, .headings, .paragraphLocating].contains(kind) ? .reading : .listening
            let unit = try await unit(subject) { $0.groups.contains { $0.kind == kind } }
            let group = try XCTUnwrap(unit.groups.first { $0.kind == kind })
            open(unit, in: "sidebar-\(subject.rawValue)")
            if subject == .listening { element("start-audio").click() }
            let first = group.questions[0].number
            element("number-\(first)").click()
            // 多选题的几个题号共用一格，全部选完才算已答。
            let isMultiple = if case .multiChoice = group.body { true } else { false }
            for question in isMultiple ? group.questions : [group.questions[0]] { try answer(question, in: group, wrongly: false) }
            XCTAssertEqual(element("number-\(first)").value as? String, "已答", "\(kind)")
            capture("机考-\(kind.rawValue)")
            exitComputerStyle()
        }
    }

    /// 配色、文字大小、笔记、交卷页，交卷后进入原生复盘界面。
    func testComputerStyleReadingUntilSubmission() async throws {
        relaunchInComputerStyle()
        let unit = try await unit(.reading) { _ in true }
        open(unit, in: "sidebar-reading")
        capture("机考-阅读")

        selectText(in: "passage")
        XCTAssert(popover("annotate-note").waitForExistence(timeout: 5))
        capture("机考-选中文字")
        popover("annotate-note").click()
        let note = element("note-field")
        XCTAssert(note.waitForExistence(timeout: 5))
        note.click()
        note.typeText("Check this again")
        element("exam-notes").click()

        // 题目部分：选中文字后高亮，再次选中时可以删除。
        selectText(in: "questions")
        popover("annotate-highlight").click()
        selectText(in: "questions")
        XCTAssert(popover("annotate-delete").waitForExistence(timeout: 5), "题目的高亮没有保存")
        popover("annotate-note").click()
        XCTAssert(element("note-field").waitForExistence(timeout: 5))
        capture("机考-笔记")
        element("exam-notes").click()

        element("exam-options").click()
        capture("机考-Options")
        for (option, name) in [("White on black", "黑底白字"), ("Yellow on black", "黑底黄字"), ("Black on white", "白底黑字")] {
            if name != "黑底白字" { element("exam-options").click() }
            element("option-contrast").click()
            window.buttons[option].firstMatch.click()
            element("close-options").click()
            if name != "白底黑字" { capture("机考-\(name)") }
        }

        element("submit").click()
        capture("机考-交卷页")
        element("confirm-submit").click()
        XCTAssert(element("score").waitForExistence(timeout: 5))
        capture("机考-交卷后复盘")
    }

    func testComputerStyleMockAndWriting() async throws {
        relaunchInComputerStyle()
        element("sidebar-mock").click()
        element("start-listening").click()
        XCTAssert(element("start-audio").waitForExistence(timeout: 30))
        capture("机考-听力开始")
        element("start-audio").click()
        XCTAssert(element("mock-audio").waitForExistence(timeout: 10))
        XCTAssertFalse(element("play-pause").exists, "模考不能控制播放")
        capture("机考-听力模考")
        element("exam-options").click()
        element("close-activity").click()
        XCTAssert(element("confirm-submit").waitForExistence(timeout: 5))
        capture("离开模考")
        element("confirm-submit").click()

        let writing = catalog.writing[0]
        open(id: writing.id, title: writing.title, in: "sidebar-writing")
        XCTAssert(element("essay").waitForExistence(timeout: 10))
        element("essay").click()
        element("essay").typeText("The diagrams show how a solar panel works.")
        XCTAssert(window.staticTexts["Words: 8"].waitForExistence(timeout: 3))
        capture("机考-写作")
        exitComputerStyle()
    }

    private func relaunchInComputerStyle() {
        app.terminate()
        isComputerStyle = true
        launch()
    }

    /// 与真实考试不同，练习可以从 Options 中退出。
    private func exitComputerStyle() {
        element("exam-options").click()
        element("close-activity").click()
        XCTAssert(element("sidebar-listening").waitForExistence(timeout: 5))
    }

    // MARK: 原生界面的面板

    /// 选中文字后，操作条应紧挨着松开鼠标的位置；打开笔记后仍在原处。
    func testAnnotationPopoverStaysNextToTheSelection() async throws {
        let unit = try await unit(.reading) { _ in true }
        open(unit, in: "sidebar-reading")
        for (container, name) in [("passage", "文章"), ("questions", "题目")] {
            let end = selectText(in: container)
            for (button, limit) in [("annotate-highlight", 90.0), ("note-field", 260.0)] {
                let target = popover(button)
                XCTAssert(target.waitForExistence(timeout: 5))
                capture("\(name)-" + (button == "note-field" ? "写笔记" : "选中文字"))
                let frame = target.frame
                XCTAssertLessThan(abs(frame.midY - end.y), limit, "\(name) \(button) 上下偏离：\(frame)，鼠标 \(end)")
                XCTAssertLessThan(abs(frame.midX - end.x), 160, "\(name) \(button) 左右偏离：\(frame)，鼠标 \(end)")
                if button == "annotate-highlight" { popover("annotate-note").click() }
            }
            app.typeKey(.escape, modifierFlags: [])
        }

        element("text-size").click()
        XCTAssert(popover("恢复默认").waitForExistence(timeout: 5))
        capture("文字大小")
        app.typeKey(.escape, modifierFlags: [])
        element("submit").click()
        XCTAssert(element("confirm-submit").waitForExistence(timeout: 5))
        capture("交卷确认")
    }

    /// 选项里的文字点一下是选择答案，拖动是选中文字，两者互不影响。
    func testOptionTextCanBeClickedAndSelected() async throws {
        let unit = try await unit(.listening) { $0.groups.contains { $0.kind == .singleChoice } }
        let group = try XCTUnwrap(unit.groups.first { $0.kind == .singleChoice })
        for style in [false, true] {
            app.terminate()
            isComputerStyle = style
            launch()
            open(unit, in: "sidebar-listening")
            if style { element("start-audio").click() }
            let question = group.questions[style ? 1 : 0]
            element("number-\(question.number)").click()
            let option = element("option-\(question.number)-\(question.options[0].label)")
            // 从文字开头拖动，只选中文字。
            let start = option.coordinate(withNormalizedOffset: CGVector(dx: 0, dy: 0.5)).withOffset(CGVector(dx: 62, dy: 0))
            start.click(forDuration: 0.2, thenDragTo: start.withOffset(CGVector(dx: 40, dy: 0)))
            XCTAssert(popover("annotate-highlight").waitForExistence(timeout: 5))
            XCTAssertEqual(element("number-\(question.number)").value as? String, "未答", "拖动不应选择答案")
            popover("annotate-highlight").click()
            start.click()
            XCTAssertEqual(element("number-\(question.number)").value as? String, "已答", "点文字应选择答案")
            capture(style ? "机考-选项文字" : "选项文字")
        }
    }

    func testAppearanceCanBeChosenInSettings() async throws {
        app.terminate()
        launch(overridesAppearance: false)
        app.typeKey(",", modifierFlags: .command)
        let settings = app.windows.containing(.any, identifier: "com_apple_SwiftUI_Settings_window").firstMatch.exists
            ? app.windows.matching(identifier: "com_apple_SwiftUI_Settings_window").firstMatch : app.windows.element(boundBy: 0)
        settings.toolbars.buttons["外观"].firstMatch.click()
        for style in ["native", "computer"] {
            let card = settings.descendants(matching: .any).matching(identifier: "appearance-\(style)").firstMatch
            XCTAssert(card.waitForExistence(timeout: 5))
            card.click()
            XCTAssert(card.isSelected)
            let attachment = XCTAttachment(screenshot: settings.screenshot())
            attachment.name = "设置-外观-\(style)"
            attachment.lifetime = .keepAlways
            add(attachment)
        }
    }

    /// 在文章或题目中较长的一段里从左向右拖动选择文字，返回松开鼠标的屏幕位置。
    @discardableResult
    private func selectText(in container: String) -> CGPoint {
        let texts = element(container).textViews
        XCTAssert(texts.firstMatch.waitForExistence(timeout: 5))
        let paragraph = (0..<min(5, texts.count)).map { texts.element(boundBy: $0) }.first { $0.frame.width > 200 } ?? texts.firstMatch
        let start = paragraph.coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: 4, dy: 10))
        let end = start.withOffset(CGVector(dx: 120, dy: 0))
        start.click(forDuration: 0.2, thenDragTo: end)
        return end.screenPoint
    }

    private func popover(_ identifier: String) -> XCUIElement {
        window.popovers.descendants(matching: .any).matching(NSPredicate(format: "identifier == %@ OR label == %@ OR title == %@", identifier, identifier, identifier)).firstMatch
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
            if isComputerStyle {
                let chip = element("chip-\(group.questions[0].number)-\(question.answers[0])")
                // 两种操作都要能用：标题题先点选项再点空位，其余直接拖过去。
                if matching.headings {
                    chip.click()
                    slot.click()
                } else {
                    chip.click(forDuration: 0.3, thenDragTo: slot)
                }
                return
            }
            slot.click()
            let option = try XCTUnwrap(matching.options.first { $0.label == question.answers[0] })
            let title = option.text.isEmpty || option.text == option.label ? option.label : "\(option.label)  \(option.text)"
            slot.menuItems[title].firstMatch.click()
        }
    }

    private func submit() {
        element("submit").click()
        let confirm = element("confirm-submit")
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
