import AppKit
import CoreAudio
import IELTSCore
import XCTest

/// Walks through the main flows, reading the answers straight from the pack. `make test-ui` passes its path in PACK_PATH; tests are skipped without it.
///
/// The tests themselves are not `async`, because XCTest can't stop such tests at the first failure.
@MainActor
final class PracticeFlowTests: XCTestCase {
    private var app = XCUIApplication()
    private var catalog: Catalog!
    private var units: [ExamUnit] = []
    private var spelling: SpellingSet!
    private var support: URL!
    /// The appearance of the exam screens, matching `ExamAppearance` in the app.
    private var isComputerStyle = false

    override func setUp() async throws {
        continueAfterFailure = false
        guard let path = ProcessInfo.processInfo.environment["PACK_PATH"], !path.isEmpty else { throw XCTSkip("PACK_PATH is not set") }
        let content = try await LibraryContent(contentsOf: URL(fileURLWithPath: path))
        catalog = content.catalog
        units = []
        for summary in catalog.exams { units.append(try await content.exam(summary.id)) }
        spelling = try await content.spelling(catalog.spelling[0].id)
        support = FileManager.default.temporaryDirectory.appendingPathComponent("IELTSExpertUITests-\(UUID().uuidString)", isDirectory: true)
        launch()
    }

    override func tearDown() async throws {
        app.terminate()
        if let support { try? FileManager.default.removeItem(at: support) }
    }

    /// Uses English unless told otherwise; nil follows the system and the settings of the app.
    private func launch(dark: Bool = false, language: String? = "en", overridesAppearance: Bool = true, choosesPack: Bool = false) {
        ignoreInterruptions()
        // The address of a bucket that refuses connections; builds for tests have none of their own.
        app.launchArguments = (choosesPack ? ["-PackBaseURL", "http://127.0.0.1:9"] : ["-PackPath", ProcessInfo.processInfo.environment["PACK_PATH"] ?? ""]) + [
            "-SupportDirectory", support.path, "-UsesOnlinePack", "NO",
            "-AutomaticUpdateChecks", "NO", "-ApplePersistenceIgnoreState", "YES", "-NSQuitAlwaysKeepsWindows", "NO",
        ] + (language.map { ["-AppleLanguages", "(\($0))"] } ?? []) + (dark ? ["-ForceDarkMode", "YES"] : []) + (overridesAppearance ? ["-ExamAppearance", isComputerStyle ? "computer" : "native"] : [])
        app.launch()
        XCTAssert(element(choosesPack ? "pack-file" : "sidebar-listening").waitForExistence(timeout: 20))
    }

    /// Before every event XCTest searches the whole app for unexpected dialogs. On the test machines this walks into the menu bar,
    /// where the system can hang for a minute per click. The app shows no such dialogs, so skip the search if XCTest allows it.
    private func ignoreInterruptions() {
        let key = "doesNotHandleUIInterruptions"
        if app.responds(to: NSSelectorFromString("setDoesNotHandleUIInterruptions:")) { app.setValue(true, forKey: key) } else { print("XCTest has no \(key)") }
    }

    // MARK: Flows

    func testReadingFromAnswerToReview() throws {
        try answerAndReview(.reading, section: "sidebar-reading", evidence: "passage")
    }

    func testListeningFromAnswerToReview() throws {
        try answerAndReview(.listening, section: "sidebar-listening", evidence: "transcript")
    }

    /// Completes a unit made of choices and blanks with one deliberate mistake, then checks the score, finds the evidence, and verifies that the record survives a restart.
    /// Opened again, it is a review until it is done again.
    private func answerAndReview(_ subject: Subject, section: String, evidence: String) throws {
        let unit = try unit(subject) { unit in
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
        assertInsideWindow(evidence, "number-\(unit.questions[0].number)", "questions", "explanations")
        capture("review-\(subject)")
        if subject == .listening {
            let sentence = window.buttons.matching(NSPredicate(format: "identifier BEGINSWITH 'sentence-'")).firstMatch
            XCTAssertNotNil(sentence.label.range(of: #"^\d+:\d\d\b"#, options: .regularExpression), "The sentence doesn't show when it starts: \(sentence.label)")
        }

        element("number-\(wrong)").click()
        element("locate").click()
        XCTAssert(element(evidence).exists)
        capture("evidence-\(subject)")
        element("close-activity").click()

        app.terminate()
        launch()
        element(section).click()
        search(unit.title)
        XCTAssert(window.staticTexts["\(total - 1)/\(total)"].waitForExistence(timeout: 5))

        func reopen() { open(unit, in: section) }
        func retake() {
            element("retake").click()
            XCTAssert(element("submit").waitForExistence(timeout: 20))
            XCTAssertEqual(element("number-\(wrong)").value as? String, "Unanswered")
            XCTAssertFalse(element("score").exists)
        }
        reopen()
        XCTAssert(element("score").waitForExistence(timeout: 5))
        XCTAssertEqual(element("number-\(wrong)").value as? String, "Incorrect")
        capture("reopened-\(subject)")
        // Without an answer, a new attempt leaves nothing. With one it is continued.
        retake()
        element("close-activity").click()
        reopen()
        XCTAssert(element("score").waitForExistence(timeout: 5))
        retake()
        let group = try XCTUnwrap(unit.groups.last)
        try answer(XCTUnwrap(group.questions.last), in: group, wrongly: false)
        element("close-activity").click()
        reopen()
        XCTAssert(element("submit").waitForExistence(timeout: 5))
        XCTAssertEqual(element("number-\(wrong)").value as? String, "Answered")

        // The mistakes can be limited to one subject.
        element("close-activity").click()
        element("sidebar-mistakes").click()
        let mistake = window.staticTexts["Question \(wrong)"].firstMatch
        XCTAssert(mistake.waitForExistence(timeout: 5))
        capture("mistakes-\(subject)")
        window.radioButtons[subject == .reading ? "Listening" : "Reading"].firstMatch.click()
        XCTAssert(mistake.waitForNonExistence(timeout: 5))
        window.radioButtons[subject == .reading ? "Reading" : "Listening"].firstMatch.click()
        XCTAssert(mistake.waitForExistence(timeout: 5))
    }

    /// A long answer isn't cut off: the field grows with it, and becomes small again.
    func testBlankGrowsWithALongAnswer() throws {
        let unit = try unit(.reading) { $0.groups.contains { $0.kind == .completion } }
        let number = try XCTUnwrap(unit.groups.first { $0.kind == .completion }).questions[0].number
        for style in ["native", "computer"] {
            if style == "computer" { relaunchInComputerStyle() }
            open(unit, in: "sidebar-reading")
            // In the exam style the blank is below the edge of the window.
            element("number-\(number)").click()
            let blank = element("blank-\(number)")
            focus(blank)
            let width = blank.frame.width
            blank.typeText("radiocarbon")
            XCTAssertEqual(blank.frame.width, width, accuracy: 1, "\(style), a short answer")
            blank.typeText(" dating of bones")
            capture("long-answer-\(style)")
            XCTAssertGreaterThan(blank.frame.width, width + 20, style)
            XCTAssertEqual(blank.value as? String, "radiocarbon dating of bones")
            blank.typeKey("a", modifierFlags: .command)
            blank.typeKey(.delete, modifierFlags: [])
            XCTAssertEqual(blank.frame.width, width, accuracy: 1, "\(style), after deleting the answer")
        }
    }

    /// The space bar plays and pauses the recording of a review, whatever was clicked last, but still writes spaces.
    func testSpacePlaysTheRecordingInAReview() throws {
        try XCTSkipUnless(hasSoundOutput, "This Mac has no sound output")
        let unit = try unit(.listening) { $0.groups.contains { $0.kind == .completion } }
        let number = try XCTUnwrap(unit.groups.first { $0.kind == .completion }).questions[0].number
        open(unit, in: "sidebar-listening")
        func assertPlaying(_ expected: Bool, _ message: String, line: UInt = #line) {
            let state = NSPredicate(format: "label == %@", expected ? "Pause" : "Play")
            XCTAssertEqual(XCTWaiter.wait(for: [XCTNSPredicateExpectation(predicate: state, object: element("play-pause"))], timeout: 5), .completed, message, line: line)
        }
        func space(after action: String, plays expected: Bool, line: UInt = #line) {
            window.typeKey(.space, modifierFlags: [])
            assertPlaying(expected, "Space after \(action)", line: line)
            // The recording of the sample is short, so the next step starts at its beginning again.
            if !expected { window.typeKey(.leftArrow, modifierFlags: [.command, .option]) }
        }

        let blank = element("blank-\(number)")
        focus(blank)
        blank.typeText("a b")
        XCTAssertEqual(blank.value as? String, "a b")
        assertPlaying(false, "Space in an answer")
        // Nor does the key play anything outside a field before the review.
        if let question = unit.groups.first(where: { $0.kind == .singleChoice })?.questions.first {
            element("option-\(question.number)-\(question.options[0].label)").click()
            space(after: "choosing an option", plays: false)
        }
        submit()
        XCTAssert(element("score").waitForExistence(timeout: 5))
        space(after: "submitting", plays: true)
        space(after: "playing", plays: false)

        element("play-pause").click()
        assertPlaying(true, "Click")
        space(after: "clicking the button", plays: false)
        element("number-\(number)").click()
        space(after: "choosing a question", plays: true)
        space(after: "playing", plays: false)
        window.buttons.matching(NSPredicate(format: "identifier BEGINSWITH 'sentence-'")).firstMatch.click()
        assertPlaying(true, "Click on a sentence")
        space(after: "clicking a sentence", plays: false)

        // Text that is only selected doesn't take the key, but a note does.
        selectText(in: "questions")
        XCTAssert(popover("annotate-note").waitForExistence(timeout: 5))
        popover("annotate-note").click()
        let note = popover("note-field")
        XCTAssert(note.waitForExistence(timeout: 5))
        note.typeText("Listen again")
        XCTAssertEqual(note.value as? String, "Listen again")
        assertPlaying(false, "Space in a note")
        popover("Save").click()
        XCTAssert(note.waitForNonExistence(timeout: 5))
        space(after: "writing a note", plays: true)
        space(after: "playing", plays: false)
        XCTAssert(element("score").exists)
    }

    /// The title column absorbs the sidebar width so the other columns stay in place.
    func testListFollowsTheSidebar() throws {
        element("sidebar-reading").click()
        let reading = try unit(.reading) { _ in true }
        let row = element("unit-\(reading.id)")
        XCTAssert(row.waitForExistence(timeout: 5))
        let toggle = element("toggle-sidebar")
        XCTAssert(toggle.waitForExistence(timeout: 5))
        let passage = window.staticTexts[reading.part == 0 ? "—" : "\(reading.part)"].firstMatch
        XCTAssertTrue(passage.exists)
        let column = passage.frame.minX
        // On a small screen the table is wider than its pane, so its columns can't stay in place.
        let fits = window.frame.width > 1100
        let start = row.frame.minX, place = toggle.frame.minX
        XCTAssertGreaterThanOrEqual(start - window.frame.minX, 190, "The sidebar is narrower than its minimum")
        toggle.click()
        Thread.sleep(forTimeInterval: 1)
        capture("sidebar-closed")
        XCTAssertLessThan(row.frame.minX, start - 100)
        if fits { XCTAssertEqual(passage.frame.minX, column, accuracy: 2, "The passage column moved") }
        XCTAssertEqual(toggle.frame.minX, place, accuracy: 2, "The button moved")
        toggle.click()
        Thread.sleep(forTimeInterval: 1)
        capture("sidebar-open")
        XCTAssertEqual(row.frame.minX, start, accuracy: 2)
        if fits { XCTAssertEqual(passage.frame.minX, column, accuracy: 2, "The passage column moved") }
        XCTAssertEqual(toggle.frame.minX, place, accuracy: 2, "The button moved")
    }

    /// The button isn't part of the toolbar, so it must follow the window through exercises and stay in step with the menu.
    func testSidebarButtonStaysUsable() throws {
        open(try unit(.reading) { _ in true }, in: "sidebar-reading")
        XCTAssertFalse(element("toggle-sidebar").exists, "The button is still there during an exercise")
        element("close-activity").click()
        XCTAssert(element("sidebar-listening").waitForExistence(timeout: 5))
        pressSidebarButton()
        window.typeKey("s", modifierFlags: [.command, .control])
        Thread.sleep(forTimeInterval: 1)
        XCTAssertEqual(element("toggle-sidebar").label, "Hide Sidebar", "The menu command")
        pressSidebarButton()
    }

    /// Full screen moves the button to another window. The Intel test machines of GitHub never finish entering full screen, so this runs on macOS 27.
    func testSidebarButtonWorksInFullScreen() throws {
        let size = window.frame.size
        window.buttons[XCUIIdentifierFullScreenWindow].click()
        XCTAssert(waitForWindow { $0.width * $0.height > size.width * size.height }, "The window didn't enter full screen")
        capture("sidebar-full-screen-open")
        pressSidebarButton()
        capture("sidebar-full-screen-closed")
        pressSidebarButton()
        app.typeKey("f", modifierFlags: .function)
        XCTAssert(waitForWindow { abs($0.height - size.height) < 2 }, "The window is still in full screen")
        pressSidebarButton()
        pressSidebarButton()
        capture("sidebar-after-full-screen")
    }

    private func pressSidebarButton() {
        let toggle = element("toggle-sidebar"), sidebar = element("sidebar-listening")
        let wasOpen = toggle.label == "Hide Sidebar"
        toggle.click()
        Thread.sleep(forTimeInterval: 1)
        XCTAssertEqual(toggle.label, wasOpen ? "Show Sidebar" : "Hide Sidebar")
        XCTAssertEqual(sidebar.exists && sidebar.isHittable, !wasOpen)
    }

    /// Waits until the window has the right size and stops moving.
    private func waitForWindow(_ isRight: (CGSize) -> Bool) -> Bool {
        for _ in 0..<90 {
            Thread.sleep(forTimeInterval: 1)
            if let size = try? window.snapshot().frame.size, isRight(size) {
                Thread.sleep(forTimeInterval: 2)
                return true
            }
        }
        return false
    }

    /// Dropping the same option twice follows the group's reuse rule and leaves the menu clickable.
    func testNativeMatchingDrag() throws {
        let unit = try unit(.listening) { $0.groups.contains { $0.kind == .matching && $0.questions.count >= 2 } }
        let group = try XCTUnwrap(unit.groups.first { $0.kind == .matching && $0.questions.count >= 2 })
        guard case .matching(let matching) = group.body else { return XCTFail("Expected a matching group") }
        open(unit, in: "sidebar-listening")
        let first = group.questions[0], second = group.questions[1]
        element("number-\(first.number)").click()
        let chip = element("chip-\(first.number)-\(first.answers[0])")
        let center = CGVector(dx: 0.5, dy: 0.5)
        for question in [first, second] {
            let slot = element("slot-\(question.number)")
            chip.coordinate(withNormalizedOffset: center).click(forDuration: 0.2, thenDragTo: slot.coordinate(withNormalizedOffset: center))
            XCTAssertEqual(element("number-\(question.number)").value as? String, "Answered")
        }
        XCTAssertEqual(element("number-\(first.number)").value as? String, matching.reusable ? "Answered" : "Unanswered")
        let slot = element("slot-\(second.number)")
        focus(slot)
        focus(slot.menuItems["Clear"].firstMatch)
        XCTAssertEqual(element("number-\(second.number)").value as? String, "Unanswered")
    }

    /// Opens a unit for each question kind and answers one question.
    func testEveryQuestionKindCanBeAnswered() throws {
        for kind in QuestionKind.allCases {
            let subject: Subject = [.judgement, .headings, .paragraphLocating].contains(kind) ? .reading : .listening
            let unit = try unit(subject) { $0.groups.contains { $0.kind == kind } }
            let group = try XCTUnwrap(unit.groups.first { $0.kind == kind })
            open(unit, in: "sidebar-\(subject)")
            let question = group.questions[0]
            element("number-\(question.number)").click()
            try answer(question, in: group, wrongly: false)
            XCTAssertEqual(element("number-\(question.number)").value as? String, "Answered", "\(kind)")
            capture("kind-\(kind)")
            element("close-activity").click()
            XCTAssert(element("sidebar-listening").waitForExistence(timeout: 5))
        }
    }

    func testEverySectionOpensInBothAppearancesAndLanguages() {
        for (dark, language) in [(false, "en"), (true, "zh-Hans")] {
            app.terminate()
            launch(dark: dark, language: language)
            XCTAssert(window.staticTexts[language == "en" ? "Listening" : "听力"].firstMatch.waitForExistence(timeout: 5), language)
            let place = element("sidebar-listening").frame.minY
            for section in ["listening", "reading", "writing", "intensive", "spelling", "recall", "mock", "history", "mistakes"] {
                element("sidebar-\(section)").click()
                XCTAssertEqual(element("sidebar-listening").frame.minY, place, accuracy: 1, "The title bar of \(section) has another height")
                capture("\(dark ? "dark" : "light")-\(language)-\(section)")
            }
        }
    }

    func testTrainingModules() throws {
        let listening = try XCTUnwrap(catalog.exams.first { $0.subject == .listening })
        open(id: listening.id, title: listening.title, in: "sidebar-intensive")
        XCTAssert(element("play-pause").waitForExistence(timeout: 10))
        // Nothing has been played yet, so this is the silence before the first sentence.
        element("dictation").click()
        XCTAssert(element("dictation-field").waitForExistence(timeout: 5))
        capture("dictation")
        element("dictation").click()
        element("play-pause").click()
        capture("intensive")
        element("close-activity").click()

        open(id: spelling.id, title: spelling.title, in: "sidebar-spelling")
        XCTAssert(element("spelling-field").waitForExistence(timeout: 10))
        element("spelling-field").typeText(spelling.items[0].answers[0] + "\r")
        XCTAssert(window.staticTexts["Correct"].waitForExistence(timeout: 3))
        capture("spelling")
        element("close-activity").click()

        let writing = catalog.writing[0]
        open(id: writing.id, title: writing.title, in: "sidebar-writing")
        XCTAssert(element("essay").waitForExistence(timeout: 10))
        focus(element("essay"))
        element("essay").typeText("The diagrams show how a solar panel works.")
        XCTAssert(window.staticTexts["8 / 150 words"].waitForExistence(timeout: 3))
        capture("writing")
        element("essay-history").click()
        assertInsideWindow("essay", "essay-versions")
        capture("writing-history")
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

    /// A heading can move between passage gaps and back to its original space in the other pane.
    func testComputerMatchingDrag() throws {
        relaunchInComputerStyle()
        func hasHeadings(_ group: QuestionGroup) -> Bool {
            guard case .matching(let matching) = group.body else { return false }
            return matching.headings && !matching.reusable && group.questions.count >= 2 && group.questions.allSatisfy { $0.paragraph != nil }
        }
        let unit = try unit(.reading) { $0.groups.contains(where: hasHeadings) }
        let group = try XCTUnwrap(unit.groups.first(where: hasHeadings))
        let first = group.questions[0], second = group.questions[1]
        open(unit, in: "sidebar-reading")
        let chip = element("chip-\(first.number)-\(first.answers[0])")
        let center = CGVector(dx: 0.5, dy: 0.5)
        // The chip disappears after the drop, so keep its position relative to the window.
        let frame = chip.frame, bounds = window.frame
        let bank = window.coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: frame.midX - bounds.minX, dy: frame.midY - bounds.minY))
        let from = element("slot-\(first.number)"), to = element("slot-\(second.number)")
        let firstMarker = element("number-\(first.number)"), secondMarker = element("number-\(second.number)")

        chip.click(forDuration: 0.2, thenDragTo: from)
        XCTAssertEqual(firstMarker.value as? String, "Answered")
        XCTAssertFalse(chip.exists)
        from.click(forDuration: 0.2, thenDragTo: firstMarker)
        XCTAssertEqual(firstMarker.value as? String, "Answered", "Dropping outside the gaps keeps the answer")
        from.click(forDuration: 0.2, thenDragTo: to)
        XCTAssertEqual(firstMarker.value as? String, "Unanswered")
        XCTAssertEqual(secondMarker.value as? String, "Answered")
        to.coordinate(withNormalizedOffset: center).click(forDuration: 0.2, thenDragTo: bank)
        XCTAssertEqual(secondMarker.value as? String, "Unanswered")
        XCTAssertTrue(chip.exists)

        chip.click()
        from.click()
        XCTAssertEqual(firstMarker.value as? String, "Answered")
        from.rightClick()
        focus(app.menuItems["Remove"].firstMatch)
        XCTAssertEqual(firstMarker.value as? String, "Unanswered")

        chip.click()
        let gap = from.coordinate(withNormalizedOffset: center)
        gap.click(forDuration: 0.05, thenDragTo: gap.withOffset(CGVector(dx: 10, dy: 0)))
        XCTAssertEqual(firstMarker.value as? String, "Answered", "A click counts even if the pointer moves inside the empty gap")
        XCUIElement.perform(withKeyModifiers: .control) { from.click() }
        focus(app.menuItems["Remove"].firstMatch)
        XCTAssertEqual(firstMarker.value as? String, "Unanswered", "A Control-click opens the menu")
    }

    /// Opens a unit for each question kind, answers it and takes a screenshot.
    func testComputerStyleAnswersEveryQuestionKind() throws {
        relaunchInComputerStyle()
        for kind in QuestionKind.allCases {
            let subject: Subject = [.judgement, .headings, .paragraphLocating].contains(kind) ? .reading : .listening
            let unit = try unit(subject) { $0.groups.contains { $0.kind == kind } }
            let group = try XCTUnwrap(unit.groups.first { $0.kind == kind })
            open(unit, in: "sidebar-\(subject)")
            if subject == .listening { element("start-audio").click() }
            let first = group.questions[0].number
            element("number-\(first)").click()
            // The numbers of a multiple-choice question share a cell, which counts as answered once all are chosen.
            let isMultiple = if case .multiChoice = group.body { true } else { false }
            for question in isMultiple ? group.questions : [group.questions[0]] { try answer(question, in: group, wrongly: false) }
            XCTAssertEqual(element("number-\(first)").value as? String, "Answered", "\(kind)")
            capture("exam-\(kind)")
            exitComputerStyle()
        }
    }

    /// Contrast, notes and the submission page; submitting leads to the native review.
    func testComputerStyleReadingUntilSubmission() throws {
        relaunchInComputerStyle()
        let unit = try unit(.reading) { _ in true }
        open(unit, in: "sidebar-reading")
        capture("exam-reading")

        let end = selectText(in: "passage")
        XCTAssert(popover("annotate-note").waitForExistence(timeout: 5))
        capture("exam-selection")
        let frame = popover("annotate-note").frame
        XCTAssertLessThan(abs(frame.midY - end.y), 60, "off vertically: \(frame), mouse at \(end)")
        XCTAssertLessThan(abs(frame.midX - end.x), 80, "off horizontally: \(frame), mouse at \(end)")
        XCTAssertGreaterThan(frame.minY, end.y, "above the text: \(frame), mouse at \(end)")
        // The box is also below text that was selected from its end, in one line or upwards.
        let origin = try XCTUnwrap((0..<5).map { paragraph(in: "passage", at: $0) }.first { $0.frame.height > 40 }, "no text with two lines").coordinate(withNormalizedOffset: .zero)
        for (name, place) in [("backwards", CGVector(dx: 180, dy: 10)), ("upwards", CGVector(dx: 240, dy: 34))] {
            let start = origin.withOffset(place)
            start.click(forDuration: 0.2, thenDragTo: origin.withOffset(CGVector(dx: 40, dy: 10)))
            XCTAssert(popover("annotate-note").waitForExistence(timeout: 5))
            capture("exam-selection-\(name)")
            let frame = popover("annotate-note").frame
            XCTAssertGreaterThan(frame.minY, start.screenPoint.y, "\(name): \(frame), the selection ends at \(start.screenPoint)")
        }
        popover("annotate-note").click()
        XCTAssert(element("note-field").waitForExistence(timeout: 5))
        // Without clicking the field first, because a new note has to have the focus.
        window.typeText("Check this again")
        XCTAssertEqual(element("note-field").value as? String, "Check this again")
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

    /// The lines of a selection stay apart, and a selection that becomes smaller leaves nothing behind.
    func testSelectionIsAsTallAsTheLetters() throws {
        relaunchInComputerStyle()
        open(try unit(.reading) { _ in true }, in: "sidebar-reading")
        // Beside the notes, there is less room for the text and it has more lines.
        element("exam-notes").click()
        Thread.sleep(forTimeInterval: 1)
        let text = try XCTUnwrap((0..<5).map { paragraph(in: "passage", at: $0) }.first { $0.frame.height > 60 }, "no text with three lines")
        let origin = text.coordinate(withNormalizedOffset: .zero)
        // The box opens where the mouse is released, away from the beginning of the lines.
        origin.withOffset(CGVector(dx: 60, dy: 10)).click(forDuration: 0.2, thenDragTo: origin.withOffset(CGVector(dx: 200, dy: text.frame.height - 12)))
        XCTAssert(popover("annotate-note").waitForExistence(timeout: 5))
        capture("exam-selection-lines")
        let lines = selectedLines(in: text)
        XCTAssertGreaterThanOrEqual(lines.count, 2, "\(lines)")
        for line in lines { XCTAssert((14...20).contains(line), "\(lines)") }

        // The first key moves the beginning of the selection to the beginning of the text, and the others move it down again.
        window.typeKey(.upArrow, modifierFlags: .shift)
        XCTAssertEqual(selectedLines(in: text).count, lines.count + 1)
        for _ in lines { window.typeKey(.downArrow, modifierFlags: .shift) }
        Thread.sleep(forTimeInterval: 0.5)
        capture("exam-selection-smaller")
        let left = selectedLines(in: text)
        XCTAssertEqual(left.count, 1, "\(left)")
        for line in left { XCTAssert((14...20).contains(line), "\(left)") }
    }

    /// The heights of what is selected at the beginning of the lines, in points.
    private func selectedLines(in text: XCUIElement) -> [Double] {
        guard let image = NSBitmapImageRep(data: text.screenshot().pngRepresentation) else { return [] }
        let scale = Double(image.pixelsHigh) / text.frame.height
        var heights: [Double] = [], height = 0.0
        for y in 0...image.pixelsHigh {
            let isSelected = y < image.pixelsHigh && (0..<Int(30 * scale)).contains { x in
                guard let color = image.colorAt(x: x, y: y)?.usingColorSpace(.sRGB) else { return false }
                return color.blueComponent - color.redComponent > 0.3
            }
            if isSelected { height += 1 / scale } else if height > 0 {
                heights.append(height)
                height = 0
            }
        }
        return heights
    }

    func testComputerStyleMockAndWriting() throws {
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
        focus(element("essay"))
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

    /// The highlighted question must be the one with the cursor, not the one that the cursor just left.
    func testCurrentQuestionFollowsTheCursor() throws {
        // Two blanks, then a question without a field.
        let unit = try unit(.listening) { $0.groups.count > 1 && $0.groups[0].kind == .completion && $0.groups[0].questions.count == 2 && $0.groups[1].kind != .completion }
        let numbers = unit.questions.map(\.number)
        func assertCurrent(_ index: Int, _ step: String) {
            XCTAssertEqual(numbers.filter { element("number-\($0)").isSelected }, [numbers[index]], "\(step), exam style: \(isComputerStyle)")
        }
        for isComputer in [false, true] {
            if isComputer { relaunchInComputerStyle() }
            open(unit, in: "sidebar-listening")
            if isComputer { element("start-audio").click() }
            element("number-\(numbers[0])").click()
            assertCurrent(0, "click")
            // The number disappears from the blank with the cursor. In the exam style it isn't part of the field, so see the screenshot.
            if !isComputer { XCTAssertEqual((0...1).map { element("blank-\(numbers[$0])").placeholderValue ?? "" }, ["", "\(numbers[1])"]) }
            capture("blank-\(isComputer ? "exam" : "native")")
            window.typeKey(.tab, modifierFlags: [])
            assertCurrent(1, "Tab from an empty field")
            window.typeKey(.tab, modifierFlags: .shift)
            assertCurrent(0, "Shift-Tab")
            window.typeText("one")
            window.typeKey(.tab, modifierFlags: [])
            assertCurrent(1, "Tab after typing")
            capture("tab-\(isComputer ? "exam" : "native")")
            window.typeText("two\r")
            assertCurrent(2, "Return after typing")
            XCTAssertEqual((0...1).map { element("blank-\(numbers[$0])").value as? String }, ["one", "two"])
        }
    }

    /// Choosing Note must put the cursor into the new note, wherever the other notes are and whether or not the panel is open.
    func testNewNotesTakeTheFocus() throws {
        relaunchInComputerStyle()
        let unit = try unit(.reading) { ($0.passage?.paragraphs.count ?? 0) > 2 }
        open(unit, in: "sidebar-reading")

        addNote(toText: 1, typing: nil)
        XCTAssertEqual(notes(), [""])
        addNote(toText: 2, typing: "below")
        XCTAssertEqual(notes(), ["", "below"])
        capture("exam-notes-second")
        element("exam-notes").click()
        addNote(toText: 0, typing: "above")
        XCTAssertEqual(notes(), ["above", "", "below"], "notes are listed in the order of the text")
        addNote(toText: 1, typing: "again")
        XCTAssertEqual(Set(notes()), ["above", "", "below", "again"])
        capture("exam-notes-order")

        // Deleting the last note closes the panel, which can still be opened without notes.
        let close = window.buttons["Close notes"].firstMatch
        for left in (0..<4).reversed() {
            XCTAssert(close.exists, "the panel closed with \(left + 1) notes left")
            window.buttons["Delete"].firstMatch.click()
            let deadline = Date().addingTimeInterval(5)
            while notes().count > left, Date() < deadline { Thread.sleep(forTimeInterval: 0.2) }
            XCTAssertEqual(notes().count, left)
        }
        XCTAssert(close.waitForNonExistence(timeout: 3), "the panel stayed open without notes")
        element("exam-notes").click()
        XCTAssert(close.waitForExistence(timeout: 3))
        Thread.sleep(forTimeInterval: 1)
        XCTAssert(close.exists)
    }

    /// The options cover the whole exam, so nothing below may change the mouse pointer or receive what is typed. Afterwards typing goes on where it stopped.
    func testOptionsCoverTheExam() throws {
        relaunchInComputerStyle()
        let unit = try unit(.reading) { $0.groups.contains { $0.kind == .completion } }
        open(unit, in: "sidebar-reading")
        let number = try XCTUnwrap(unit.groups.first { $0.kind == .completion }?.questions.first).number
        let blank = "blank-\(number)"
        element("number-\(number)").click()
        let places = [center(of: element("passage").textViews.element(boundBy: 1)), center(of: element(blank))]
        let arrow = pointer(at: center(of: element("exam-options")))
        for place in places { XCTAssertNotEqual(pointer(at: place), arrow, "text has the pointer of buttons") }
        focus(element(blank))
        window.typeKey("a", modifierFlags: [])

        element("exam-options").click()
        XCTAssert(element("close-options").waitForExistence(timeout: 5))
        for place in places { XCTAssertEqual(pointer(at: place), arrow, "the text below the options sets the pointer") }
        window.typeKey("b", modifierFlags: [])
        capture("exam-options-cover")
        window.typeKey(.escape, modifierFlags: [])
        XCTAssert(element("close-options").waitForNonExistence(timeout: 5))
        window.typeKey("c", modifierFlags: [])
        XCTAssertEqual(element(blank).value as? String, "ac")
        XCTAssertNotEqual(pointer(at: places[0]), arrow)

        // The cursor stays in the blank when another question becomes the current one. Giving it back must not change that.
        let other = element("number-\(try XCTUnwrap(unit.groups.first { $0.kind != .completion }?.questions.first).number)")
        other.click()
        element("exam-options").click()
        element("close-options").click()
        XCTAssert(element("close-options").waitForNonExistence(timeout: 5))
        XCTAssert(other.isSelected, "the options changed the current question")
        exitComputerStyle()

        let writing = catalog.writing[0]
        open(id: writing.id, title: writing.title, in: "sidebar-writing")
        XCTAssert(element("essay").waitForExistence(timeout: 10))
        let essay = center(of: element("essay"))
        focus(element("essay"))
        window.typeKey("a", modifierFlags: [])
        element("exam-options").click()
        XCTAssert(element("close-options").waitForExistence(timeout: 5))
        XCTAssertEqual(pointer(at: essay), arrow, "the essay below the options sets the pointer")
        window.typeKey("b", modifierFlags: [])
        element("close-options").click()
        XCTAssert(element("close-options").waitForNonExistence(timeout: 5))
        window.typeKey("c", modifierFlags: [])
        XCTAssertEqual(element("essay").value as? String, "ac")
        exitComputerStyle()
    }

    /// A fixed place in the window, which stays the same when the element moves or disappears.
    private func center(of element: XCUIElement) -> XCUICoordinate {
        window.coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: element.frame.midX - window.frame.minX, dy: element.frame.midY - window.frame.minY))
    }

    /// Identifies the mouse pointer by its hot spot. Comes from a little further left, because the pointer only changes when the mouse moves.
    private func pointer(at place: XCUICoordinate) -> NSPoint? {
        place.withOffset(CGVector(dx: -12, dy: 0)).hover()
        place.hover()
        Thread.sleep(forTimeInterval: 0.5)
        return NSCursor.currentSystem?.hotSpot
    }

    private func addNote(toText index: Int, typing text: String?) {
        let count = notes().count
        selectText(in: "passage", at: index, offset: count * 8)
        XCTAssert(popover("annotate-note").waitForExistence(timeout: 5))
        popover("annotate-note").click()
        XCTAssert(window.descendants(matching: .any).matching(identifier: "note-field").element(boundBy: count).waitForExistence(timeout: 5))
        if let text { window.typeText(text) }
    }

    /// The text of all notes, from top to bottom.
    private func notes() -> [String] {
        window.descendants(matching: .any).matching(identifier: "note-field").allElementsBoundByIndex.map { $0.value as? String ?? "" }
    }

    // MARK: Question pack

    /// The standard edition asks where the questions come from. There is no server here, so choosing the online pack has to offer a way out.
    func testQuestionPackIsChosenOnFirstLaunch() throws {
        app.terminate()
        launch(choosesPack: true)
        capture("pack-chooser")
        element("pack-online").click()
        XCTAssert(window.buttons["Choose a File…"].firstMatch.waitForExistence(timeout: 60))
        capture("pack-offline")
    }

    // MARK: Native panels

    /// The actions must appear right next to where the mouse was released, and the note editor must stay there.
    func testAnnotationPopoverStaysNextToTheSelection() throws {
        let unit = try unit(.reading) { _ in true }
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
            window.typeKey(.escape, modifierFlags: [])
        }

        let paragraph = element("passage").textViews.element(boundBy: 1)
        let height = paragraph.frame.height
        element("text-size").click()
        Thread.sleep(forTimeInterval: 1)
        // The popover of a toolbar button is hidden from the test, so this clicks where the end of the slider and the reset button have to be.
        let button = element("text-size").coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5))
        button.withOffset(CGVector(dx: 70, dy: 88)).click()
        Thread.sleep(forTimeInterval: 1)
        capture("text-size")
        XCTAssertGreaterThan(paragraph.frame.height, height + 10, "the text did not become bigger")
        button.withOffset(CGVector(dx: 0, dy: 123)).click()
        Thread.sleep(forTimeInterval: 1)
        XCTAssertEqual(paragraph.frame.height, height, accuracy: 1, "the text did not go back to its default size")
        window.typeKey(.escape, modifierFlags: [])
        element("submit").click()
        XCTAssert(element("confirm-submit").waitForExistence(timeout: 5))
        capture("submit-confirmation")
    }

    /// A click on option text chooses the answer and a drag selects text, without interfering with each other.
    func testOptionTextCanBeClickedAndSelected() throws {
        let unit = try unit(.listening) { $0.groups.contains { $0.kind == .singleChoice } }
        let group = try XCTUnwrap(unit.groups.first { $0.kind == .singleChoice })
        for style in [false, true] {
            app.terminate()
            isComputerStyle = style
            launch()
            open(unit, in: "sidebar-listening")
            if style { element("start-audio").click() }
            let question = group.questions[0]
            element("number-\(question.number)").click()
            // The answer from the first round is saved, so the second round takes another option.
            let option = element("option-\(question.number)-\(question.options[style ? 1 : 0].label)")
            // Drag from the start of the text to select part of it.
            let start = option.coordinate(withNormalizedOffset: CGVector(dx: 0, dy: 0.5)).withOffset(CGVector(dx: 62, dy: 0))
            let end = start.withOffset(CGVector(dx: 40, dy: 0))
            start.click(forDuration: 0.2, thenDragTo: end)
            Thread.sleep(forTimeInterval: 1)
            capture(style ? "exam-option-popover" : "option-popover")
            XCTAssertFalse(option.isSelected, "a drag must not choose the answer")
            XCTAssertFalse(isHighlighted(option, isComputerStyle: style))
            // An option is a single button for assistive apps and hides the popover from the test, so this clicks where Highlight has to be.
            end.withOffset(style ? CGVector(dx: 23, dy: 45) : CGVector(dx: 43, dy: 41)).click()
            Thread.sleep(forTimeInterval: 1)
            XCTAssert(isHighlighted(option, isComputerStyle: style), "the text was not highlighted")
            XCTAssertFalse(option.isSelected)
            start.click()
            XCTAssert(option.isSelected, "a click on the text must choose the answer")
            capture(style ? "exam-option-text" : "option-text")
        }
    }

    /// Looks for the highlight colour in the picture of an option.
    private func isHighlighted(_ option: XCUIElement, isComputerStyle: Bool) -> Bool {
        guard let image = NSBitmapImageRep(data: option.screenshot().pngRepresentation) else { return false }
        var count = 0
        for x in 0..<image.pixelsWide {
            for y in 0..<image.pixelsHigh {
                guard let color = image.colorAt(x: x, y: y)?.usingColorSpace(.sRGB) else { continue }
                let (red, green, blue) = (color.redComponent, color.greenComponent, color.blueComponent)
                // Native yellow is translucent. Its brightness depends on the light or dark background.
                let yellow = (0...0.15).contains(red - green) && green - blue > 0.14
                let darkRed = abs(red - 0.49) < 0.12 && abs(green - 0.29) < 0.12 && abs(blue - 0.35) < 0.12
                if isComputerStyle ? darkRed : yellow { count += 1 }
            }
        }
        return count > 100
    }

    func testAppearanceCanBeChosenInSettings() throws {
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
    func testLanguageCanBeChosenInSettings() throws {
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
        ignoreInterruptions()
        XCTAssert(app.wait(for: .runningForeground, timeout: 20), "the app did not come back")
        XCTAssert(window.staticTexts["听力"].firstMatch.waitForExistence(timeout: 20))
        settings = openSettings()
        capture("settings-language-chinese", of: settings)
        choose("跟随系统", in: settings)
    }

    private func choose(_ language: String, in settings: XCUIElement) {
        // The window opens on the page that was used last.
        settings.toolbars.buttons.firstMatch.click()
        let picker = settings.descendants(matching: .any).matching(identifier: "language").firstMatch
        XCTAssert(picker.waitForExistence(timeout: 5))
        focus(picker)
        focus(picker.menuItems[language].firstMatch)
    }

    private func openSettings() -> XCUIElement {
        window.typeKey(",", modifierFlags: .command)
        let settings = app.children(matching: .window).matching(identifier: "com_apple_SwiftUI_Settings_window").firstMatch
        XCTAssert(settings.waitForExistence(timeout: 10))
        return settings
    }

    /// Drags from left to right in a longer piece of text and returns the screen position where the mouse was released.
    @discardableResult
    private func selectText(in container: String, at index: Int = 0, offset: Int = 0) -> CGPoint {
        let start = paragraph(in: container, at: index).coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: 4 + CGFloat(offset), dy: 10))
        let end = start.withOffset(CGVector(dx: 120, dy: 0))
        start.click(forDuration: 0.2, thenDragTo: end)
        return end.screenPoint
    }

    /// A longer piece of text.
    private func paragraph(in container: String, at index: Int = 0) -> XCUIElement {
        let texts = element(container).textViews
        XCTAssert(texts.firstMatch.waitForExistence(timeout: 5))
        let paragraphs = (0..<min(5 + index, texts.count)).map { texts.element(boundBy: $0) }.filter { $0.frame.width > 200 }
        return paragraphs.indices.contains(index) ? paragraphs[index] : texts.firstMatch
    }

    /// The popover of the exam style is a window of its own.
    private func popover(_ identifier: String) -> XCUIElement {
        (isComputerStyle ? app.children(matching: .any).matching(identifier: "annotation-popover") : window.descendants(matching: .popover)).descendants(matching: .any).matching(NSPredicate(format: "identifier == %@ OR label == %@ OR title == %@", identifier, identifier, identifier)).firstMatch
    }

    // MARK: Interaction

    /// Virtual machines can be without one, and then nothing plays.
    private var hasSoundOutput: Bool {
        var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultOutputDevice, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var device = AudioDeviceID(kAudioObjectUnknown), size = UInt32(MemoryLayout<AudioDeviceID>.size)
        return AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &device) == noErr && device != kAudioObjectUnknown
    }

    /// Search inside the window only. Starting from the app walks the menu bar, which can hang while the system prepares its icons.
    private var window: XCUIElement { app.children(matching: .window).matching(NSPredicate(format: "identifier != 'annotation-popover'")).firstMatch }

    private func unit(_ subject: Subject, where matches: (ExamUnit) -> Bool) throws -> ExamUnit {
        guard let unit = units.first(where: { $0.subject == subject && matches($0) }) else { throw XCTSkip("the pack has no matching unit") }
        return unit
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
        focus(field)
        field.typeKey("a", modifierFlags: .command)
        field.typeText(title)
    }

    private func answer(_ question: Question, in group: QuestionGroup, wrongly: Bool) throws {
        switch group.body {
        case .completion:
            let field = element("blank-\(question.number)")
            focus(field)
            field.typeText(wrongly ? "zzz" : question.answers[0])
        case .singleChoice:
            let label = wrongly ? question.options.first { !question.answers.contains($0.label) }?.label : question.answers[0]
            element("option-\(question.number)-\(try XCTUnwrap(label))").click()
        case .multiChoice:
            // All questions of the group share one list of options.
            element("option-\(group.questions[0].number)-\(question.answers[0])").click()
        case .labelling:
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
            focus(slot)
            let option = try XCTUnwrap(matching.options.first { $0.label == question.answers[0] })
            let title = option.text.isEmpty || option.text == option.label ? option.label : "\(option.label)  \(option.text)"
            focus(slot.menuItems[title].firstMatch)
        }
    }

    /// Clicks by position. For text fields and menus, `click()` makes XCTest search the whole app again, which can hang in the menu bar.
    private func focus(_ element: XCUIElement) {
        element.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).click()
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

    /// Opening a pane at the side must not push anything over the edges of the window. Waits until the pane has moved in.
    private func assertInsideWindow(_ identifiers: String..., file: StaticString = #filePath, line: UInt = #line) {
        let bounds = window.frame
        for identifier in identifiers {
            let element = element(identifier)
            let deadline = Date(timeIntervalSinceNow: 5)
            var frame = CGRect.null
            repeat {
                frame = element.exists ? element.frame : .null
                if !frame.isNull, frame.minX >= bounds.minX - 1, frame.maxX <= bounds.maxX + 1 { break }
                Thread.sleep(forTimeInterval: 0.2)
            } while Date() < deadline
            XCTAssert(!frame.isNull && frame.minX >= bounds.minX - 1 && frame.maxX <= bounds.maxX + 1, "\(identifier) \(frame) is not inside the window \(bounds)", file: file, line: line)
        }
    }

    private func capture(_ name: String, of element: XCUIElement? = nil) {
        let attachment = XCTAttachment(screenshot: (element ?? window).screenshot())
        attachment.name = name
        attachment.lifetime = .keepAlways
        add(attachment)
    }
}
