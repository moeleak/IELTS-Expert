import AppKit
import Testing
@testable import IELTSExpert

/// The box with Note and Highlight in the exam style is always below the text, wherever the window is.
@MainActor @Suite struct ExamPopoverTests {
    private static let height: CGFloat = 300

    /// Opens the box for a line of text in a window and returns the frame of the box and the line, both on the screen.
    private func place(line: NSRect, windowAt origin: NSPoint) -> (box: NSRect, line: NSRect) {
        let window = NSWindow(contentRect: NSRect(origin: origin, size: NSSize(width: 500, height: Self.height)), styleMask: .borderless, backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        let text = NSView(frame: NSRect(x: 0, y: 0, width: 500, height: Self.height))
        window.contentView = text
        window.setFrameOrigin(origin)
        window.orderFront(nil)
        let popover = ExamPopover(actions: [AnnotationAction(kind: .note, title: "Note") {}, AnnotationAction(kind: .highlight, title: "Highlight") {}], theme: ExamTheme(contrast: .blackOnWhite, size: .regular))
        popover.show(at: line, in: text)
        defer {
            popover.close()
            window.close()
        }
        return (popover.frame.insetBy(dx: ExamPopoverBox.margin, dy: ExamPopoverBox.margin), window.convertToScreen(text.convert(line, to: nil)))
    }

    @Test(arguments: [250, 150, 4]) func boxIsBelowTheTextAndReachesOutOfTheWindow(y: CGFloat) throws {
        let screen = try #require(NSScreen.main).visibleFrame
        let origin = NSPoint(x: screen.minX + 50, y: screen.minY + 200)
        let (box, line) = place(line: NSRect(x: 200, y: y, width: 2, height: 20), windowAt: origin)
        #expect(box.maxY == line.minY - 8)
        #expect(abs(box.midX - line.midX) <= 1)
        // Only the last line has less room in the window than the box needs.
        #expect((box.minY < origin.y) == (y == 4))
    }

    @Test func boxStaysOnTheScreen() throws {
        let screen = try #require(NSScreen.main).visibleFrame
        let (box, line) = place(line: NSRect(x: 200, y: 4, width: 2, height: 20), windowAt: NSPoint(x: screen.minX + 50, y: screen.minY))
        #expect(box.minY == screen.minY)
        #expect(box.minY < line.minY)
    }
}
