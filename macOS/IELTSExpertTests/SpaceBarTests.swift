import AppKit
import SwiftUI
import Testing
@testable import IELTSExpert

/// Who gets the space bar during a review.
@MainActor @Suite struct SpaceBarTests {
    private final class Counter { var count = 0 }

    private func makeWindow(_ view: some View) -> NSWindow {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 300, height: 200), styleMask: [.titled], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: view)
        window.contentView?.layoutSubtreeIfNeeded()
        return window
    }

    private func press(_ characters: String = " ", code: UInt16 = 49, modifiers: NSEvent.ModifierFlags = [], isRepeat: Bool = false, in window: NSWindow) throws {
        NSApp.sendEvent(try #require(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: modifiers, timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: window.windowNumber, context: nil,
            characters: characters, charactersIgnoringModifiers: characters, isARepeat: isRepeat, keyCode: code)))
    }

    @Test func spaceIsForTheReviewUnlessTextIsWritten() throws {
        let counter = Counter()
        let window = makeWindow(SpaceBar { counter.count += 1 }), other = makeWindow(Color.clear)
        defer { [window, other].forEach { $0.close() } }
        try press(in: window)
        #expect(counter.count == 1)
        // Caps Lock changes nothing, and holding the key down counts once.
        try press(modifiers: .capsLock, in: window)
        try press(isRepeat: true, in: window)
        #expect(counter.count == 2)

        try press("a", code: 0, in: window)
        for modifiers in [NSEvent.ModifierFlags.shift, .control, .option] { try press(modifiers: modifiers, in: window) }
        try press(in: other)
        #expect(counter.count == 2, "another key or another window")

        // Text that can be selected has no use for the key, but text that is being written has.
        let text = NSTextView(frame: NSRect(x: 0, y: 0, width: 100, height: 50))
        window.contentView?.addSubview(text)
        text.isEditable = false
        #expect(window.makeFirstResponder(text))
        try press(in: window)
        #expect(counter.count == 3)
        text.isEditable = true
        try press(in: window)
        #expect(counter.count == 3)
        #expect(window.makeFirstResponder(nil))
        try press(in: window)
        #expect(counter.count == 4)

        window.contentView = nil
        try press(in: window)
        #expect(counter.count == 4, "the review is closed")
    }

    /// With "Keyboard navigation", the space bar presses the button that has the focus.
    @Test func spacePressesTheButtonThatWasReachedWithTheKeyboard() {
        let window = makeWindow(Color.clear), text = NSTextView()
        defer { window.close() }
        text.isEditable = false
        for focus in [NSButton(), NSPopUpButton(), NSView()] {
            #expect(SpaceBarView.needsSpace(focus, hasKeyboardNavigation: true))
            #expect(!SpaceBarView.needsSpace(focus, hasKeyboardNavigation: false))
        }
        for focus in [window, text, NSSlider()] { #expect(!SpaceBarView.needsSpace(focus, hasKeyboardNavigation: true)) }
    }
}
