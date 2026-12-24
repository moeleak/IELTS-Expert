import AppKit
import IELTSCore
import SwiftUI

/// Both panes share a preview and the drop targets of this exam, including headings in the passage.
@Observable final class OptionDragContext {
    let targets = NSHashTable<OptionDropTarget.Target>.weakObjects()
    @ObservationIgnored weak var overlay: NSView?
}

/// Keep the preview above both scroll views. A system drag would reorder a separate
/// window as the pointer moves and could animate the preview after the drop.
struct OptionDragOverlay: NSViewRepresentable {
    let drag: OptionDragContext

    func makeNSView(context: Context) -> Canvas {
        let view = Canvas()
        drag.overlay = view
        return view
    }

    func updateNSView(_ view: Canvas, context: Context) {}

    final class Canvas: NSView {
        override func hitTest(_ point: NSPoint) -> NSView? { nil }
    }
}

struct OptionDropTarget: NSViewRepresentable {
    @Environment(OptionDragContext.self) private var drag
    let groupID: String
    var isTargeted: Binding<Bool> = .constant(false)
    let place: (OptionPayload) -> Void

    func makeNSView(context: Context) -> Target {
        let view = Target()
        drag.targets.add(view)
        return view
    }

    func updateNSView(_ view: Target, context: Context) {
        view.target = self
    }

    final class Target: NSView {
        var target: OptionDropTarget?

        // Leave ordinary clicks to the menu or option underneath.
        override func hitTest(_ point: NSPoint) -> NSView? { nil }

        func contains(_ point: CGPoint, in window: NSWindow) -> Bool {
            guard self.window === window else { return false }
            let local = convert(point, from: nil)
            // A non-clipping view's visibleRect can extend beyond its bounds.
            return bounds.contains(local) && visibleRect.contains(local) && !isHiddenOrHasHiddenAncestor
        }
    }
}

extension View {
    func draggableOption(_ payload: OptionPayload?, onClick: (() -> Void)? = nil) -> some View {
        overlay { OptionDragSource(payload: payload, onClick: onClick, preview: self) }
    }
}

private struct OptionDragSource<Preview: View>: NSViewRepresentable {
    @Environment(OptionDragContext.self) private var drag
    let payload: OptionPayload?
    let onClick: (() -> Void)?
    let preview: Preview

    func makeNSView(context: Context) -> OptionMouseView { OptionMouseView() }

    func updateNSView(_ view: OptionMouseView, context: Context) {
        view.payload = payload
        view.onClick = onClick
        view.drag = drag
        let environment = context.environment
        view.image = { size in
            let renderer = ImageRenderer(content: preview.frame(width: size.width, height: size.height).environment(\.self, environment))
            renderer.scale = environment.displayScale
            return renderer.nsImage
        }
    }
}

private final class OptionMouseView: NSView {
    var payload: OptionPayload?
    var onClick: (() -> Void)?
    var drag: OptionDragContext?
    var image: ((CGSize) -> NSImage?)?
    private var start: CGPoint?

    override func mouseDown(with event: NSEvent) {
        // This view has no menu, so hand a Control-click to the one behind it, like a right click.
        if event.modifierFlags.contains(.control) { return rightMouseDown(with: event) }
        start = event.locationInWindow
    }

    override func mouseUp(with event: NSEvent) {
        if start != nil, bounds.contains(convert(event.locationInWindow, from: nil)) { onClick?() }
        start = nil
    }

    override func mouseDragged(with event: NSEvent) {
        // Without an option to drag, this stays a click even if the pointer moves a little.
        guard let start, let payload, hypot(event.locationInWindow.x - start.x, event.locationInWindow.y - start.y) >= 3 else { return }
        self.start = nil
        guard let window, let drag, let overlay = drag.overlay else { return }
        let targets = drag.targets.allObjects.filter { $0.window === window && $0.target?.groupID == payload.groupId }
        let preview = NSImageView(frame: convert(bounds, to: overlay))
        preview.image = image?(bounds.size)
        preview.alphaValue = 0.85
        preview.wantsLayer = true
        overlay.addSubview(preview)
        NSCursor.closedHand.push()
        let destination = track(event, from: start, in: window, preview: preview, targets: targets)
        preview.removeFromSuperview()
        NSCursor.pop()
        destination?.place(payload)
    }

    /// The preview and the window both use an unflipped coordinate system.
    /// Only update SwiftUI when the pointer crosses a target.
    private func track(_ event: NSEvent, from start: CGPoint, in window: NSWindow, preview: NSImageView, targets: [OptionDropTarget.Target]) -> OptionDropTarget? {
        let origin = preview.frame.origin
        let panes = Set(targets.compactMap(\.enclosingScrollView))
        let scrollInterval = 1.0 / 30
        var nextScroll = CACurrentMediaTime() + scrollInterval
        var point = event.locationInWindow
        var current: OptionDropTarget.Target?
        var destination: OptionDropTarget?
        var isReleased = false

        func move() {
            preview.setFrameOrigin(CGPoint(x: origin.x + point.x - start.x, y: origin.y + point.y - start.y))
            let next = targets.first { $0.contains(point, in: window) }
            if next !== current {
                current?.target?.isTargeted.wrappedValue = false
                current = next
                current?.target?.isTargeted.wrappedValue = true
            }
        }

        move()
        window.trackEvents(matching: [.leftMouseDragged, .leftMouseUp, .keyDown, .scrollWheel], timeout: scrollInterval, mode: .eventTracking) { event, stop in
            guard self.window === window, window.isKeyWindow else { stop.pointee = true; return }
            if let event {
                switch event.type {
                case .leftMouseUp:
                    destination = targets.first { $0.contains(event.locationInWindow, in: window) }?.target
                    stop.pointee = true
                    return
                case .keyDown:
                    if event.keyCode == 53 { stop.pointee = true } // Escape
                    return
                case .scrollWheel: window.sendEvent(event)
                default: break
                }
                point = event.locationInWindow
            } else if NSEvent.pressedMouseButtons & 1 == 0 {
                // The button can be up before its event arrives. Give up only if none came by the next timeout.
                stop.pointee = ObjCBool(isReleased)
                isReleased = true
                return
            }
            let now = CACurrentMediaTime()
            var scrolled = false
            if now >= nextScroll {
                nextScroll = now + scrollInterval
                scrolled = self.scroll(at: point, in: panes)
            }
            if event != nil || scrolled { move() }
        }
        current?.target?.isTargeted.wrappedValue = false
        return destination
    }

    /// Reveal more gaps while the pointer rests near either edge of a long passage or question list.
    private func scroll(at point: CGPoint, in panes: Set<NSScrollView>) -> Bool {
        for pane in panes {
            guard let document = pane.documentView else { continue }
            let local = document.convert(point, from: nil)
            let visible = pane.documentVisibleRect
            guard visible.contains(local), !visible.insetBy(dx: 0, dy: 16).contains(local) else { continue }
            return document.scrollToVisible(CGRect(x: local.x, y: local.y - 16, width: 1, height: 32))
        }
        return false
    }
}
