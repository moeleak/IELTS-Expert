import AppKit
import SwiftUI

/// Performs an action when someone presses the space bar in the window of this view, unless the control with the focus needs the key itself.
///
/// Not `onKeyPress`, which needs the focus, and not the keyboard shortcut of a button or menu, which doesn't get the key while text that can be selected has the focus.
struct SpaceBar: NSViewRepresentable {
    let action: () -> Void

    init(action: @escaping () -> Void) { self.action = action }

    func makeNSView(context: Context) -> SpaceBarView { SpaceBarView() }
    func updateNSView(_ view: SpaceBarView, context: Context) { view.action = action }
}

/// Looks at the keys before they reach a control, as long as it is in a window.
final class SpaceBarView: NSView {
    var action: (() -> Void)?
    private var monitor: Any?

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        monitor.map(NSEvent.removeMonitor)
        monitor = window == nil ? nil : NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            self?.takes(event) == true ? nil : event
        }
    }

    private func takes(_ event: NSEvent) -> Bool {
        guard event.keyCode == 49, event.modifierFlags.isDisjoint(with: [.command, .option, .control, .shift]), let window, event.window === window, window.attachedSheet == nil,
              !Self.needsSpace(window.firstResponder, hasKeyboardNavigation: NSApp.isFullKeyboardAccessEnabled) else { return false }
        // Holding the key down counts once.
        if !event.isARepeat { action?() }
        return true
    }

    /// Whether the focus uses the space bar itself: to write, or as a click after someone went to a control with the keyboard.
    ///
    /// Controls only get the focus when "Keyboard navigation" is on in the system settings. For those of SwiftUI it can be a private view that doesn't tell what it is.
    /// Without a focused control it is the window or text that can be selected.
    static func needsSpace(_ focus: NSResponder?, hasKeyboardNavigation: Bool) -> Bool {
        if let text = focus as? NSText { return text.isEditable }
        return hasKeyboardNavigation && focus is NSView && !(focus is NSSlider)
    }
}
