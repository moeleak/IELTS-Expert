import IELTSPackKit
import XCTest

/// Walks through the main flows, reading the answers straight from the pack. `make test-ui` passes its path in PACK_PATH; tests are skipped without it.
@MainActor
final class PracticeFlowTests: XCTestCase {
    private var app = XCUIApplication()
    private var reader: PackReader!
    private var catalog: Catalog!
    private var support: URL!
    /// The appearance of the exam screens, matching `ExamAppearance` in the app.
    private var isComputerStyle = false

    override func setUp() async throws {
        continueAfterFailure = false
        guard let path = ProcessInfo.processInfo.environment["PACK_PATH"], !path.isEmpty else { throw XCTSkip("PACK_PATH is not set") }
        reader = try await PackReader(contentsOf: URL(fileURLWithPath: path))
        catalog = try await reader.catalog()
        support = FileManager.default.temporaryDirectory.appendingPathComponent("IELTSExpertUITests-\(UUID().uuidString)", isDirectory: true)
        launch()
    }

    override func tearDown() async throws {
        app.terminate()
        if let support { try? FileManager.default.removeItem(at: support) }
    }

    /// Uses English unless told otherwise; nil follows the system and the settings of the app.
    private func launch(dark: Bool = false, language: String? = "en", overridesAppearance: Bool = true) {
        app.launchArguments = [
            "-PackPath", ProcessInfo.processInfo.environment["PACK_PATH"] ?? "", "-SupportDirectory", support.path,
            "-AutomaticUpdateChecks", "NO", "-ApplePersistenceIgnoreState", "YES", "-NSQuitAlwaysKeepsWindows", "NO",
        ] + (language.map { ["-AppleLanguages", "(\($0))"] } ?? []) + (dark ? ["-ForceDarkMode", "YES"] : []) + (overridesAppearance ? ["-ExamAppearance", isComputerStyle ? "computer" : "native"] : [])
        app.launch()
        XCTAssert(element("sidebar-listening").waitForExistence(timeout: 20))
    }

    // MARK: Flows

    func testReadingFromAnswerToReview() async throws {
        try await answerAndReview(.reading, section: "sidebar-reading", evidence: "passage")
    }

    func testListeningFromAnswerToReview() async throws {
        try await answerAndReview(.listening, section: "sidebar-listening", evidence: "transcript")
    }

    /// Completes a unit made of choices and blanks with one deliberate mistake, then checks the score, finds the evidence, and verifies that the record survives a restart.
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
        capture("review-\(subject.rawValue)")

        element("number-\(wrong)").click()
        element("locate").click()
        XCTAssert(element(evidence).exists)
        capture("evidence-\(subject.rawValue)")
        element("close-activity").click()

        app.terminate()
        launch()
        element(section).click()
        search(unit.title)
        XCTAssert(window.staticTexts["\(total - 1)/\(total)"].waitForExistence(timeout: 5))
    }

    /// Opens a unit for each question kind and answers one question.
    func testEveryQuestionKindCanBeAnswered() async throws {
        for kind in QuestionKind.allCases {
            let subject: Subject = [.judgement, .headings, .paragraphLocating].contains(kind) ? .reading : .listening
            let unit = try await unit(subject) { $0.groups.contains { $0.kind == kind } }
            let group = try XCTUnwrap(unit.groups.first { $0.kind == kind })
            open(unit, in: "sidebar-\(subject.rawValue)")
            let question = group.questions[0]
            element("number-\(question.number)").click()
            try answer(question, in: group, wrongly: false)
            XCTAssertEqual(element("number-\(question.number)").value as? String, "Answered", "\(kind)")
            capture("kind-\(kind.rawValue)")
            element("close-activity").click()
            XCTAssert(element("sidebar-listening").waitForExistence(timeout: 5))
        }
    }

    func testEverySectionOpensInBothAppearancesAndLanguages() {
        for (dark, language) in [(false, "en"), (true, "zh-Hans")] {
            app.terminate()
            launch(dark: dark, language: language)
            XCTAssert(window.staticTexts[language == "en" ? "Listening" : "听力"].firstMatch.waitForExistence(timeout: 5), language)
            for section in ["listening", "reading", "writing", "intensive", "spelling", "recall", "mock", "history", "mistakes"] {
                element("sidebar-\(section)").click()
                capture("\(dark ? "dark" : "light")-\(language)-\(section)")
            }
        }
    }

    func testTrainingModules() async throws {
        let listening = try XCTUnwrap(catalog.exams.first { $0.subject == .listening })
        open(id: listening.id, title: listening.title, in: "sidebar-intensive")
        XCTAssert(element("play-pause").waitForExistence(timeout: 10))
        element("play-pause").click()
        capture("intensive")
        element("dictation").click()
        XCTAssert(element("dictation-field").waitForExistence(timeout: 5))
        capture("dictation")
        element("close-activity").click()

        let spelling = try await reader.spelling(catalog.spelling[0].id)
        open(id: spelling.id, title: spelling.title, in: "sidebar-spelling")
        XCTAssert(element("spelling-field").waitForExistence(timeout: 10))
        element("spelling-field").typeText(spelling.items[0].answers[0] + "\r")
        XCTAssert(window.staticTexts["Correct"].waitForExistence(timeout: 3))
        capture("spelling")
        element("close-activity").click()

        let writing = catalog.writing[0]
        open(id: writing.id, title: writing.title, in: "sidebar-writing")
        XCTAssert(element("essay").waitForExistence(timeout: 10))
        element("essay").click()
        element("essay").typeText("The diagrams show how a solar panel works.")
        XCTAssert(window.staticTexts["8 / 150 words"].waitForExistence(timeout: 3))
        capture("writing")
        element("close-activity").click()

        let recall = catalog.recall[0]
        open(id: recall.id, title: recall.title, in: "sidebar-recall")
        XCTAssert(element("close-activity").waitForExistence(timeout: 10))
        capture("recall")
    }

    func testMockExamKeepsRunningAndCanBeLeft() {
        element("sidebar-mock").click()
        element("start-listening").click()
        XCTAssert(element("mock-audio").waitForExistence(timeout: 30))
        XCTAssertFalse(element("play-pause").exists, "a mock exam has no playback controls")
        XCTAssert(element("part-2").exists)
        capture("mock-listening")
        element("close-activity").click()
        XCTAssert(element("confirm-submit").waitForExistence(timeout: 5))
        element("confirm-submit").click()
        element("sidebar-history").click()
        XCTAssert(window.staticTexts["Not submitted"].waitForExistence(timeout: 5))
    }

    // MARK: Exam style

    /// Opens a unit for each question kind, answers it and takes a screenshot.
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
            // The numbers of a multiple-choice question share a cell, which counts as answered once all are chosen.
            let isMultiple = if case .multiChoice = group.body { true } else { false }
            for question in isMultiple ? group.questions : [group.questions[0]] { try answer(question, in: group, wrongly: false) }
            XCTAssertEqual(element("number-\(first)").value as? String, "Answered", "\(kind)")
            capture("exam-\(kind.rawValue)")
            exitComputerStyle()
        }
    }

    /// Contrast, notes and the submission page; submitting leads to the native review.
    func testComputerStyleReadingUntilSubmission() async throws {
        relaunchInComputerStyle()
        let unit = try await unit(.reading) { _ in true }
        open(unit, in: "sidebar-reading")
        capture("exam-reading")

        selectText(in: "passage")
        XCTAssert(popover("annotate-note").waitForExistence(timeout: 5))
        capture("exam-selection")
        popover("annotate-note").click()
        let note = element("note-field")
        XCTAssert(note.waitForExistence(timeout: 5))
        note.click()
        note.typeText("Check this again")
        element("exam-notes").click()

        // Questions: highlight selected text, then select it again to find the delete action.
        selectText(in: "questions")
        popover("annotate-highlight").click()
        selectText(in: "questions")
        XCTAssert(popover("annotate-delete").waitForExistence(timeout: 5), "the highlight in the question was not saved")
        popover("annotate-note").click()
        XCTAssert(element("note-field").waitForExistence(timeout: 5))
        capture("exam-notes-panel")
        element("exam-notes").click()

        element("exam-options").click()
        capture("exam-options")
        for (option, name) in [("White on black", "white-on-black"), ("Yellow on black", "yellow-on-black"), ("Black on white", "black-on-white")] {
            if name != "white-on-black" { element("exam-options").click() }
            element("option-contrast").click()
            window.buttons[option].firstMatch.click()
            element("close-options").click()
            if name != "black-on-white" { capture("exam-\(name)") }
        }

        element("submit").click()
        capture("exam-submission")
        element("confirm-submit").click()
        XCTAssert(element("score").waitForExistence(timeout: 5))
        capture("exam-review")
    }

    func testComputerStyleMockAndWriting() async throws {
        relaunchInComputerStyle()
        element("sidebar-mock").click()
        element("start-listening").click()
        XCTAssert(element("start-audio").waitForExistence(timeout: 30))
        capture("exam-listening-start")
        element("start-audio").click()
        XCTAssert(element("mock-audio").waitForExistence(timeout: 10))
        XCTAssertFalse(element("play-pause").exists, "a mock exam has no playback controls")
        capture("exam-mock-listening")
        element("exam-options").click()
        element("close-activity").click()
        XCTAssert(element("confirm-submit").waitForExistence(timeout: 5))
        capture("mock-leave")
        element("confirm-submit").click()

        let writing = catalog.writing[0]
        open(id: writing.id, title: writing.title, in: "sidebar-writing")
        XCTAssert(element("essay").waitForExistence(timeout: 10))
        element("essay").click()
        element("essay").typeText("The diagrams show how a solar panel works.")
        XCTAssert(window.staticTexts["Words: 8"].waitForExistence(timeout: 3))
        capture("exam-writing")
        exitComputerStyle()
    }

    private func relaunchInComputerStyle() {
        app.terminate()
        isComputerStyle = true
        launch()
    }

    /// Unlike the real exam, a practice can be left from the options.
    private func exitComputerStyle() {
        element("exam-options").click()
        element("close-activity").click()
        XCTAssert(element("sidebar-listening").waitForExistence(timeout: 5))
    }

    // MARK: Native panels

    /// The actions must appear right next to where the mouse was released, and the note editor must stay there.
    func testAnnotationPopoverStaysNextToTheSelection() async throws {
        let unit = try await unit(.reading) { _ in true }
        open(unit, in: "sidebar-reading")
        for container in ["passage", "questions"] {
            let end = selectText(in: container)
            for (button, limit) in [("annotate-highlight", 90.0), ("note-field", 260.0)] {
                let target = popover(button)
                XCTAssert(target.waitForExistence(timeout: 5))
                capture("\(container)-" + (button == "note-field" ? "note" : "selection"))
                let frame = target.frame
                XCTAssertLessThan(abs(frame.midY - end.y), limit, "\(container) \(button) is off vertically: \(frame), mouse at \(end)")
                XCTAssertLessThan(abs(frame.midX - end.x), 160, "\(container) \(button) is off horizontally: \(frame), mouse at \(end)")
                if button == "annotate-highlight" { popover("annotate-note").click() }
            }
            app.typeKey(.escape, modifierFlags: [])
        }

        element("text-size").click()
        XCTAssert(popover("Reset to Default").waitForExistence(timeout: 5))
        capture("text-size")
        app.typeKey(.escape, modifierFlags: [])
        element("submit").click()
        XCTAssert(element("confirm-submit").waitForExistence(timeout: 5))
        capture("submit-confirmation")
    }

    /// A click on option text chooses the answer and a drag selects text, without interfering with each other.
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
            // Drag from the start of the text to select part of it.
            let start = option.coordinate(withNormalizedOffset: CGVector(dx: 0, dy: 0.5)).withOffset(CGVector(dx: 62, dy: 0))
            start.click(forDuration: 0.2, thenDragTo: start.withOffset(CGVector(dx: 40, dy: 0)))
            XCTAssert(popover("annotate-highlight").waitForExistence(timeout: 5))
            XCTAssertEqual(element("number-\(question.number)").value as? String, "Unanswered", "a drag must not choose the answer")
            popover("annotate-highlight").click()
            start.click()
            XCTAssertEqual(element("number-\(question.number)").value as? String, "Answered", "a click on the text must choose the answer")
            capture(style ? "exam-option-text" : "option-text")
        }
    }

    func testAppearanceCanBeChosenInSettings() async throws {
        app.terminate()
        launch(overridesAppearance: false)
        let settings = openSettings()
        settings.toolbars.buttons["Appearance"].firstMatch.click()
        for style in ["native", "computer"] {
            let card = settings.descendants(matching: .any).matching(identifier: "appearance-\(style)").firstMatch
            XCTAssert(card.waitForExistence(timeout: 5))
            card.click()
            XCTAssert(card.isSelected)
            capture("settings-appearance-\(style)", of: settings)
        }
    }

    /// Chooses Chinese, restarts from the settings, and goes back to the system language.
    func testLanguageCanBeChosenInSettings() async throws {
        app.terminate()
        launch(language: nil)
        XCTAssert(window.staticTexts["Listening"].firstMatch.exists, "the system language of the test machine is not English")
        var settings = openSettings()
        choose("简体中文", in: settings)
        let restart = settings.buttons["Restart Now"].firstMatch
        XCTAssert(restart.waitForExistence(timeout: 5))
        capture("settings-language", of: settings)
        restart.click()
        XCTAssert(app.wait(for: .notRunning, timeout: 15))

        app = XCUIApplication()
        XCTAssert(app.wait(for: .runningForeground, timeout: 20), "the app did not come back")
        XCTAssert(window.staticTexts["听力"].firstMatch.waitForExistence(timeout: 20))
        settings = openSettings()
        capture("settings-language-chinese", of: settings)
        choose("跟随系统", in: settings)
    }

    private func choose(_ language: String, in settings: XCUIElement) {
        let picker = settings.descendants(matching: .any).matching(identifier: "language").firstMatch
        XCTAssert(picker.waitForExistence(timeout: 5))
        picker.click()
        picker.menuItems[language].firstMatch.click()
    }

    private func openSettings() -> XCUIElement {
        app.typeKey(",", modifierFlags: .command)
        let settings = app.windows.matching(identifier: "com_apple_SwiftUI_Settings_window").firstMatch
        return settings.waitForExistence(timeout: 5) ? settings : app.windows.element(boundBy: 0)
    }

    /// Drags from left to right in a longer piece of text and returns the screen position where the mouse was released.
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

    // MARK: Interaction

    /// Search inside the window only. Starting from the app walks the menu bar, which can hang while the system prepares its icons.
    private var window: XCUIElement { app.children(matching: .window).firstMatch }

    private func unit(_ subject: Subject, where matches: (ExamUnit) -> Bool) async throws -> ExamUnit {
        for summary in catalog.exams where summary.subject == subject {
            let unit = try await reader.exam(summary.id)
            if matches(unit) { return unit }
        }
        throw XCTSkip("the pack has no matching unit")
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
                // Both ways must work: click the option and then the gap for headings, drag for the rest.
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

    private func capture(_ name: String, of element: XCUIElement? = nil) {
        let attachment = XCTAttachment(screenshot: (element ?? window).screenshot())
        attachment.name = name
        attachment.lifetime = .keepAlways
        add(attachment)
    }
}
