import AppKit

/// The box with Note and Highlight in the exam style: flat, with a thin frame, small corners and a little arrow, as in the computer-delivered exam.
///
/// A system popover can't look like this, because its corners, material and arrow are fixed.
/// It appears at once, without an animation.
/// This window never becomes key, so the selection stays active and typing still reaches the exam.
final class ExamPopover: NSPanel {
    /// Between the line of text and the box; the arrow is inside this space.
    private static let gap: CGFloat = 8

    private let box: ExamPopoverBox
    private var line = NSRect.zero
    private var prefersAbove = false
    private var observers: [NSObjectProtocol] = []
    private var monitor: Any?
    private weak var text: NSView?

    init(actions: [AnnotationAction], theme: ExamTheme) {
        box = ExamPopoverBox(actions: actions, theme: theme)
        super.init(contentRect: box.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        contentView = box
        isReleasedWhenClosed = false
        isOpaque = false
        backgroundColor = .clear
        // The box draws its own shadow, which is softer than the one of a window.
        hasShadow = false
        animationBehavior = .none
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    // Without a title bar it would not be listed for assistive apps.
    override func isAccessibilityElement() -> Bool { true }
    override func accessibilityRole() -> NSAccessibility.Role? { .window }
    override func accessibilitySubrole() -> NSAccessibility.Subrole? { .floatingWindow }
    override func accessibilityIdentifier() -> String { "annotation-popover" }

    /// `line` is in the coordinates of `text`. Like in the exam, the box goes below the text, or above it after selecting backwards.
    func show(at line: NSRect, above prefersAbove: Bool, in text: NSView) {
        guard let window = text.window else { return }
        self.line = line
        self.text = text
        self.prefersAbove = prefersAbove
        place()
        window.addChildWindow(self, ordered: .above)
        closeWhenDone(in: window)
    }

    override func close() {
        guard let parent else { return }
        observers.forEach(NotificationCenter.default.removeObserver)
        observers = []
        monitor.map(NSEvent.removeMonitor)
        monitor = nil
        parent.removeChildWindow(self)
        super.close()
    }

    /// Scrolling moves the box along with the text. A click elsewhere, Escape or resizing the window closes it.
    private func closeWhenDone(in window: NSWindow) {
        let observe = { [weak self] (name: Notification.Name, object: Any?, action: @escaping @MainActor @Sendable (ExamPopover) -> Void) in
            let token = NotificationCenter.default.addObserver(forName: name, object: object, queue: nil) { _ in
                MainActor.assumeIsolated { if let self { action(self) } }
            }
            self?.observers.append(token)
        }
        if let clip = text?.enclosingScrollView?.contentView {
            clip.postsBoundsChangedNotifications = true
            observe(NSView.boundsDidChangeNotification, clip) { popover in
                if popover.text?.visibleRect.intersects(popover.line) == true { popover.place() } else { popover.close() }
            }
        }
        observe(NSWindow.didResizeNotification, window) { $0.close() }
        observe(NSWindow.willCloseNotification, window) { $0.close() }
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .keyDown]) { [weak self] event in
            guard let self, event.window !== self else { return event }
            let isEscape = event.type == .keyDown && event.keyCode == 53
            if event.type == .keyDown, !isEscape { return event }
            close()
            return isEscape ? nil : event
        }
    }

    private func place() {
        guard let text, let window = text.window else { return }
        let target = window.convertToScreen(text.convert(line, to: nil))
        let bounds = window.convertToScreen(window.contentLayoutRect)
        let size = box.boxSize
        let above = target.maxY + Self.gap, below = target.minY - Self.gap - size.height
        let isAbove = prefersAbove ? above + size.height <= bounds.maxY : below < bounds.minY
        let x = min(max(target.midX - size.width / 2, bounds.minX + 4), bounds.maxX - 4 - size.width).rounded()
        box.point(at: target.midX - x, isAbove: isAbove)
        setFrame(NSRect(x: x, y: isAbove ? above : below, width: size.width, height: size.height).insetBy(dx: -ExamPopoverBox.margin, dy: -ExamPopoverBox.margin), display: true)
    }
}

/// Draws the frame and arrow, and holds the buttons.
final class ExamPopoverBox: NSView {
    /// Room for the shadow and the arrow.
    static let margin: CGFloat = 16
    private static let arrow: CGFloat = 5.5

    let boxSize: NSSize
    private let theme: ExamTheme
    private var arrowX: CGFloat = 0
    private var isAbove = false

    init(actions: [AnnotationAction], theme: ExamTheme) {
        self.theme = theme
        let buttons = actions.map { ExamPopoverButton(action: $0, theme: theme) }
        let height = buttons.map(\.frame.height).max() ?? 0
        boxSize = NSSize(width: buttons.map(\.frame.width).reduce(2, +), height: height + 2)
        super.init(frame: NSRect(origin: .zero, size: boxSize).insetBy(dx: -Self.margin, dy: -Self.margin))
        setFrameOrigin(.zero)
        var x = Self.margin + 1
        for button in buttons {
            button.frame = NSRect(x: x, y: Self.margin + 1, width: button.frame.width, height: height)
            x += button.frame.width
            addSubview(button)
        }
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError() }

    override var isFlipped: Bool { true }

    func point(at x: CGFloat, isAbove: Bool) {
        arrowX = min(max(x, Self.arrow + 4), boxSize.width - Self.arrow - 4)
        self.isAbove = isAbove
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        // Half a point inside, so that the frame covers whole points.
        let outline = outline(of: NSRect(origin: NSPoint(x: Self.margin, y: Self.margin), size: boxSize).insetBy(dx: 0.5, dy: 0.5))
        NSGraphicsContext.saveGraphicsState()
        let shadow = NSShadow()
        shadow.shadowColor = theme.nsColor(\.text).withAlphaComponent(0.25)
        shadow.shadowOffset = NSSize(width: 0, height: -2)
        shadow.shadowBlurRadius = 10
        shadow.set()
        theme.nsColor(\.background).setFill()
        outline.fill()
        NSGraphicsContext.restoreGraphicsState()
        theme.nsColor(\.popoverFrame).setStroke()
        outline.stroke()
    }

    private func outline(of frame: NSRect) -> NSBezierPath {
        let path = NSBezierPath(), arrow = Self.arrow, x = Self.margin + arrowX
        let corners = [
            NSPoint(x: frame.minX, y: frame.minY), NSPoint(x: frame.maxX, y: frame.minY),
            NSPoint(x: frame.maxX, y: frame.maxY), NSPoint(x: frame.minX, y: frame.maxY),
        ]
        path.move(to: NSPoint(x: frame.minX, y: frame.midY))
        for (index, corner) in corners.enumerated() {
            path.appendArc(from: corner, to: corners[(index + 1) % 4], radius: 3.5)
            if index == 0, !isAbove {
                path.line(to: NSPoint(x: x - arrow, y: frame.minY))
                path.line(to: NSPoint(x: x, y: frame.minY - arrow))
                path.line(to: NSPoint(x: x + arrow, y: frame.minY))
            } else if index == 2, isAbove {
                path.line(to: NSPoint(x: x + arrow, y: frame.maxY))
                path.line(to: NSPoint(x: x, y: frame.maxY + arrow))
                path.line(to: NSPoint(x: x - arrow, y: frame.maxY))
            }
        }
        path.close()
        return path
    }
}

/// An icon above a label. Only their colour changes under the pointer.
private final class ExamPopoverButton: NSButton {
    private let item: AnnotationAction
    private let theme: ExamTheme
    private var isHovering = false { didSet { needsDisplay = true } }

    init(action: AnnotationAction, theme: ExamTheme) {
        item = action
        self.theme = theme
        super.init(frame: .zero)
        isBordered = false
        title = action.title
        target = self
        self.action = #selector(run)
        setAccessibilityLabel(action.title.replacingOccurrences(of: "\n", with: " "))
        setAccessibilityIdentifier(action.id)
        let label = label(.black).size()
        setFrameSize(NSSize(width: label.width.rounded(.up) + 20, height: 32 + label.height.rounded(.up) + 9))
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError() }

    override var isFlipped: Bool { true }
    override var focusRingType: NSFocusRingType { get { .none } set {} }

    /// The window is never key, and the first click must already count.
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    @objc private func run() { item.perform() }

    private func label(_ color: NSColor) -> NSAttributedString {
        let style = NSMutableParagraphStyle()
        style.alignment = .center
        style.minimumLineHeight = 12
        style.maximumLineHeight = 12
        return NSAttributedString(string: item.title, attributes: [.font: NSFont(name: "Arial", size: 12) ?? .systemFont(ofSize: 12), .foregroundColor: color, .paragraphStyle: style])
    }

    override func draw(_ dirtyRect: NSRect) {
        let color = theme.nsColor(isHovering || isHighlighted ? \.popoverHover : \.popoverText)
        NSGraphicsContext.saveGraphicsState()
        let transform = NSAffineTransform()
        transform.translateX(by: (bounds.midX - 8).rounded(), yBy: 10)
        transform.concat()
        color.set()
        item.kind.drawExamIcon()
        NSGraphicsContext.restoreGraphicsState()
        label(color).draw(in: NSRect(x: 0, y: 32, width: bounds.width, height: bounds.height - 32))
    }

    // MARK: Pointer

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self))
    }

    override func mouseEntered(with event: NSEvent) {
        isHovering = true
        NSCursor.pointingHand.set()
    }

    override func mouseExited(with event: NSEvent) {
        isHovering = false
        NSCursor.arrow.set()
    }
}

extension AnnotationAction.Kind {
    /// Draws the icon with the current colour, 16 points wide and from the top down.
    fileprivate func drawExamIcon() {
        let path = NSBezierPath()
        path.windingRule = .evenOdd
        switch self {
        case .note:
            // A speech bubble with a tail at the bottom right and two quotation marks cut out.
            path.appendRoundedRect(NSRect(x: 0, y: 0, width: 16, height: 13), xRadius: 1, yRadius: 1)
            for x: CGFloat in [4, 9] {
                path.move(to: NSPoint(x: x + 3, y: 3))
                path.curve(to: NSPoint(x: x, y: 7.5), controlPoint1: NSPoint(x: x + 1, y: 3.4), controlPoint2: NSPoint(x: x, y: 5))
                path.appendArc(withCenter: NSPoint(x: x + 1.5, y: 7.5), radius: 1.5, startAngle: 180, endAngle: 270, clockwise: true)
                path.curve(to: NSPoint(x: x + 3, y: 4), controlPoint1: NSPoint(x: x + 1.6, y: 5), controlPoint2: NSPoint(x: x + 2, y: 4.3))
                path.close()
            }
            path.fill()
            let tail = NSBezierPath()
            tail.move(to: NSPoint(x: 11.5, y: 12.6))
            tail.line(to: NSPoint(x: 16, y: 16))
            tail.line(to: NSPoint(x: 16, y: 12))
            tail.fill()
        case .highlight:
            // A marker standing on a line.
            path.appendRoundedRect(NSRect(x: 9, y: 0.5, width: 4, height: 8), xRadius: 1, yRadius: 1)
            path.move(to: NSPoint(x: 9.5, y: 9))
            path.line(to: NSPoint(x: 12.5, y: 9))
            path.line(to: NSPoint(x: 12.5, y: 11.4))
            path.line(to: NSPoint(x: 9.5, y: 13.2))
            path.close()
            path.appendRoundedRect(NSRect(x: 0, y: 14, width: 13, height: 2), xRadius: 1, yRadius: 1)
            path.fill()
        case .delete:
            // A bin with its lid.
            path.move(to: NSPoint(x: 2, y: 4))
            path.line(to: NSPoint(x: 14, y: 4))
            path.line(to: NSPoint(x: 12, y: 15))
            path.line(to: NSPoint(x: 4, y: 15))
            path.close()
            path.move(to: NSPoint(x: 1, y: 1))
            path.line(to: NSPoint(x: 15, y: 1))
            path.lineWidth = 2
            path.lineJoinStyle = .round
            path.lineCapStyle = .round
            path.stroke()
        }
    }
}
