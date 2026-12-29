import AppKit
import IELTSCore
import SwiftUI

/// The part of `AnnotatedText` that displays and selects text.
struct SelectableText: NSViewRepresentable {
    let engine: TextEngine
    let content: TextContent
    let metrics: TextMetrics
    let isSecondary: Bool
    /// Colours of the exam style; nil in the native appearance.
    let theme: ExamTheme?
    let marks: [AnnotationMark]
    let evidence: NSRange?
    let anchor: String
    let annotations: AnnotationActions?
    let onClick: (() -> Void)?

    func makeNSView(context: Context) -> AnnotatedTextView {
        let view = AnnotatedTextView(engine: engine)
        engine.view = view
        return view
    }

    func updateNSView(_ view: AnnotatedTextView, context: Context) {
        view.anchor = anchor
        view.annotations = annotations
        view.onClick = onClick
        view.show(.init(content: content, metrics: metrics, isSecondary: isSecondary, theme: theme, marks: marks, evidence: evidence))
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: AnnotatedTextView, context: Context) -> CGSize? { proposal.replacingUnspecifiedDimensions() }
}

class AnnotatedTextView: NSTextView {
    struct Display: Equatable {
        var content: TextContent
        var metrics: TextMetrics
        var isSecondary: Bool
        var theme: ExamTheme?
        var marks: [AnnotationMark]
        var evidence: NSRange?
    }

    var anchor = ""
    var annotations: AnnotationActions?
    var onClick: (() -> Void)?
    private let engine: TextEngine
    private var display: Display?
    private var blanks: [BlankAttachment] = []
    private weak var popover: AnnotationPopover?
    /// Replaces the popover in the exam style.
    private weak var examPopover: ExamPopover?

    private var marks: [AnnotationMark] { display?.marks ?? [] }
    private var theme: ExamTheme? { display?.theme }

    /// A hand-built TextKit 1 stack has to retain its own storage.
    private let ownedStorage: NSTextStorage

    init(engine: TextEngine = TextEngine()) {
        self.engine = engine
        let storage = NSTextStorage()
        let manager = TextBackgroundLayoutManager()
        let container = NSTextContainer(size: CGSize(width: 0, height: CGFloat.greatestFiniteMagnitude))
        container.lineFragmentPadding = 0
        container.widthTracksTextView = true
        manager.addTextContainer(container)
        storage.addLayoutManager(manager)
        ownedStorage = storage
        super.init(frame: .zero, textContainer: container)
        isEditable = false
        isSelectable = true
        drawsBackground = false
        textContainerInset = .zero
        isVerticallyResizable = false
        isHorizontallyResizable = false
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError() }

    /// Questions contain a lot of text, and Tab should go straight to the next blank.
    override var canBecomeKeyView: Bool { false }

    /// Each piece of text has its own selection. Clear it when focus moves away, so that only one is visible at a time.
    override func resignFirstResponder() -> Bool {
        guard super.resignFirstResponder() else { return false }
        setSelectedRange(NSRange(location: selectedRange().location, length: 0))
        return true
    }

    // MARK: Display

    /// Draws the text again as a whole. NSTextView only redraws what has changed, and when a selection becomes smaller and its lines don't begin
    /// at whole points, thin lines of it are left above and below the text.
    override func setSelectedRanges(_ ranges: [NSValue], affinity: NSSelectionAffinity, stillSelecting: Bool) {
        super.setSelectedRanges(ranges, affinity: affinity, stillSelecting: stillSelecting)
        needsDisplay = true
    }

    func show(_ display: Display) {
        guard display != self.display, let storage = textStorage else { return }
        // Keep the selection when only the styling changed.
        let selection = self.display?.content == display.content ? selectedRange() : NSRange(location: 0, length: 0)
        self.display = display
        blanks = display.content.blanks.map { _ in BlankAttachment() }
        if let boxes = engine.boxes(for: bounds.width) {
            for (blank, box) in zip(blanks, boxes) { blank.box = box }
        }
        storage.setAttributedString(styled(display))
        selectedTextAttributes = display.theme.map { [.backgroundColor: $0.nsColor(\.selection), .foregroundColor: $0.nsColor(\.selectionText)] } ?? [.backgroundColor: NSColor.selectedTextBackgroundColor]
        setSelectedRange(selection)
    }

    override func setFrameSize(_ newSize: NSSize) {
        super.setFrameSize(newSize)
        updateBlanks()
    }

    func updateBlanks() {
        guard !blanks.isEmpty, let boxes = engine.boxes(for: bounds.width), boxes != blanks.map(\.box) else { return }
        for (blank, box) in zip(blanks, boxes) { blank.box = box }
        layoutManager?.invalidateLayout(forCharacterRange: NSRange(location: 0, length: textStorage?.length ?? 0), actualCharacterRange: nil)
        needsDisplay = true
    }

    private func styled(_ display: Display) -> NSAttributedString {
        let text = display.metrics.attributed(display.content, blanks: blanks)
        let whole = NSRange(location: 0, length: text.length)
        text.addAttribute(.foregroundColor, value: display.theme?.nsColor(\.text) ?? (display.isSecondary ? .secondaryLabelColor : .labelColor), range: whole)
        for mark in display.marks {
            // Text may become shorter after a pack update; ignore whatever is out of range.
            let range = NSIntersectionRange(mark.range, whole)
            if let theme = display.theme {
                text.addAttributes([.backgroundColor: theme.nsColor(mark.note == nil ? \.highlight : \.note), .foregroundColor: theme.nsColor(\.annotatedText)], range: range)
                continue
            }
            text.addAttribute(.backgroundColor, value: NSColor.systemYellow.withAlphaComponent(0.35), range: range)
            if mark.note != nil { text.addAttributes([.underlineStyle: NSUnderlineStyle.thick.rawValue, .underlineColor: NSColor.systemOrange], range: range) }
        }
        if let evidence = display.evidence { text.addAttribute(.backgroundColor, value: NSColor.systemGreen.withAlphaComponent(0.3), range: NSIntersectionRange(evidence, whole)) }
        return text
    }

    // MARK: Interaction

    /// `super.mouseDown` returns only after the mouse is released, so the selection is final here.
    override func mouseDown(with event: NSEvent) {
        let start = convert(event.locationInWindow, from: nil)
        super.mouseDown(with: event)
        let selection = selectedRange()
        if selection.length > 0, let window {
            let end = convert(window.mouseLocationOutsideOfEventStream, from: nil)
            // The box of the exam style goes below all of the selected text, also when it was selected from its end.
            let isUpwards = theme != nil && start.y - end.y > lineRect(for: selection, near: end).height / 2
            if annotations != nil { showActions(for: selection, near: isUpwards ? start : end) }
        } else if let onClick {
            onClick()
        } else if let mark = mark(at: event) {
            showActions(for: mark, near: start)
        }
    }

    // With a selection, NSTextView looks for services that accept the text whenever the mouse moves over it. macOS 26 loads all sharing extensions
    // on the main thread for this, which can block the app for minutes. The app has its own actions for a selection, so only set the cursor then.
    // It also shows the text cursor when something else covers the text.
    override func mouseEntered(with event: NSEvent) { if !setsCursorOnly(for: event) { super.mouseEntered(with: event) } }
    override func mouseMoved(with event: NSEvent) { if !setsCursorOnly(for: event) { super.mouseMoved(with: event) } }
    override func cursorUpdate(with event: NSEvent) { if !setsCursorOnly(for: event) { super.cursorUpdate(with: event) } }

    private func setsCursorOnly(for event: NSEvent) -> Bool {
        // Blanks and other controls above the text have their own cursors.
        let isCovered = event.window !== window || window?.contentView?.hitTest(event.locationInWindow) !== self
        guard isCovered || selectedRange().length > 0 else { return false }
        if !isCovered { NSCursor.iBeam.set() }
        return true
    }

    override func menu(for event: NSEvent) -> NSMenu? {
        let menu = super.menu(for: event)
        guard annotations != nil else { return menu }
        var items: [NSMenuItem] = []
        if selectedRange().length > 0 { items.append(NSMenuItem(title: theme == nil ? String(localized: "Highlight") : "Highlight", action: #selector(highlightSelection), keyEquivalent: "")) }
        if let mark = mark(at: event) {
            let item = NSMenuItem(title: deleteTitle(for: [mark]).replacingOccurrences(of: "\n", with: " "), action: #selector(deleteMark), keyEquivalent: "")
            item.representedObject = mark.id
            items.append(item)
        }
        guard !items.isEmpty else { return menu }
        for item in items.reversed() {
            item.target = self
            menu?.insertItem(item, at: 0)
        }
        menu?.insertItem(.separator(), at: items.count)
        return menu
    }

    @objc private func highlightSelection() {
        let selection = selectedRange()
        if selection.length > 0 { add(selection, note: nil) }
    }

    @objc private func deleteMark(_ item: NSMenuItem) {
        if let id = item.representedObject as? Int64 { annotations?.delete(id) }
    }

    private func add(_ range: NSRange, note: String?) {
        guard let display else { return }
        annotations?.add(anchor, range, display.content.text, note)
    }

    private func deleteTitle(for marks: [AnnotationMark]) -> String {
        let hasNote = marks.contains { $0.note != nil }
        return theme == nil ? (hasNote ? String(localized: "Delete Note") : String(localized: "Remove Highlight")) : (hasNote ? "Delete\nNote" : "Delete\nHighlight")
    }

    private func mark(at event: NSEvent) -> AnnotationMark? {
        guard let layoutManager, let textContainer, textStorage?.length ?? 0 > 0 else { return nil }
        let point = convert(event.locationInWindow, from: nil)
        let glyph = layoutManager.glyphIndex(for: point, in: textContainer)
        guard layoutManager.boundingRect(forGlyphRange: NSRange(location: glyph, length: 1), in: textContainer).contains(point) else { return nil }
        let character = layoutManager.characterIndexForGlyph(at: glyph)
        return marks.last { NSLocationInRange(character, $0.range) }
    }

    // MARK: Popovers

    private func showActions(for selection: NSRange, near point: NSPoint) {
        let line = lineRect(for: selection, near: point)
        let touched = marks.filter { NSIntersectionRange($0.range, selection).length > 0 }
        let add = { [weak self] (note: String?) in
            self?.closePopover()
            self?.add(selection, note: note)
            self?.setSelectedRange(NSRange(location: selection.location, length: 0))
        }
        let isEnglish = theme != nil
        var actions = [
            AnnotationAction(kind: .note, title: isEnglish ? "Note" : String(localized: "Note")) { [weak self] in
                // In the exam style notes are written in the panel on the right.
                if isEnglish { add("") } else { self?.popover?.replace(with: NoteEditor(note: "", onSave: add, onDelete: nil)) }
            },
            AnnotationAction(kind: .highlight, title: isEnglish ? "Highlight" : String(localized: "Highlight")) { add(nil) },
        ]
        // A click on option text chooses the answer, so existing annotations are deleted from here.
        if !touched.isEmpty {
            actions.append(AnnotationAction(kind: .delete, title: deleteTitle(for: touched)) { [weak self] in
                self?.closePopover()
                for mark in touched { self?.annotations?.delete(mark.id) }
            })
        }
        present(actions, at: line)
    }

    private func showActions(for mark: AnnotationMark, near point: NSPoint) {
        let line = lineRect(for: mark.range, near: point)
        let delete = AnnotationAction(kind: .delete, title: deleteTitle(for: [mark])) { [weak self] in
            self?.closePopover()
            self?.annotations?.delete(mark.id)
        }
        let editor = NoteEditor(note: mark.note ?? "", onSave: { [weak self] note in
            self?.closePopover()
            self?.annotations?.update(mark.id, note)
        }, onDelete: delete.perform)
        if theme != nil {
            if mark.note != nil { annotations?.open(mark.id) } else { present([delete], at: line) }
        } else if mark.note != nil {
            present(editor, at: line)
        } else {
            present([AnnotationAction(kind: .note, title: String(localized: "Note")) { [weak self] in self?.popover?.replace(with: editor) }, delete], at: line)
        }
    }

    private func present(_ actions: [AnnotationAction], at line: NSRect) {
        guard let theme else { return present(AnnotationMenu(actions: actions), at: line) }
        closePopover()
        let popover = ExamPopover(actions: actions, theme: theme)
        examPopover = popover
        popover.show(at: line, in: self)
    }

    private func present(_ content: some View, at line: NSRect) {
        closePopover()
        let popover = AnnotationPopover()
        self.popover = popover
        popover.show(content, below: line, in: self)
    }

    private func closePopover() {
        popover?.close()
        examPopover?.close()
    }

    /// Going to another part removes the text while its popover may still be open.
    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        if window == nil { closePopover() }
    }

    /// A selection can span several lines. Use the line closest to `point` and its horizontal position, so that the popover appears right where the mouse was released.
    private func lineRect(for range: NSRange, near point: NSPoint) -> NSRect {
        guard let layoutManager, let textContainer else { return .zero }
        let glyphs = layoutManager.glyphRange(forCharacterRange: range, actualCharacterRange: nil)
        var lines: [NSRect] = []
        layoutManager.enumerateEnclosingRects(forGlyphRange: glyphs, withinSelectedGlyphRange: NSRange(location: NSNotFound, length: 0), in: textContainer) { rect, _ in lines.append(rect) }
        // Selecting text can scroll the page, so the line where it began may be out of sight.
        let visible = lines.filter { $0.intersects(visibleRect) }
        guard let line = (visible.isEmpty ? lines : visible).min(by: { abs($0.midY - point.y) < abs($1.midY - point.y) }) else { return .zero }
        let x = min(max(point.x, line.minX), line.maxX)
        return NSRect(x: x - 1, y: line.minY, width: 2, height: line.height)
    }
}
