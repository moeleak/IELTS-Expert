import AppKit
import SwiftData
import SwiftUI

/// `AnnotatedText` 中负责显示和选中文字的部分。
struct SelectableText: NSViewRepresentable {
    let engine: TextEngine
    let content: TextContent
    let metrics: TextMetrics
    let isSecondary: Bool
    /// 机考界面的配色，原生界面为 nil。
    let theme: ExamTheme?
    let marks: [AnnotationMark]
    let evidence: NSRange?
    let anchor: String
    let annotations: AnnotationActions?
    let onClick: (() -> Void)?

    func makeNSView(context: Context) -> AnnotatedTextView {
        let view = AnnotatedTextView()
        engine.view = view
        return view
    }

    func updateNSView(_ view: AnnotatedTextView, context: Context) {
        view.anchor = anchor
        view.annotations = annotations
        view.onClick = onClick
        view.show(.init(content: content, metrics: metrics, isSecondary: isSecondary, theme: theme, marks: marks, evidence: evidence), boxes: engine.boxes)
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: AnnotatedTextView, context: Context) -> CGSize? { proposal.replacingUnspecifiedDimensions() }
}

final class AnnotatedTextView: NSTextView {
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
    private var display: Display?
    private var blanks: [BlankAttachment] = []
    private weak var popover: AnnotationPopover?

    private var marks: [AnnotationMark] { display?.marks ?? [] }
    private var theme: ExamTheme? { display?.theme }

    /// 手动搭建的 TextKit 1 结构需要自己持有 storage。
    private let ownedStorage: NSTextStorage

    init() {
        let storage = NSTextStorage()
        let manager = NSLayoutManager()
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

    /// 题目里的文字很多，按 Tab 时应该直接到下一个填空框。
    override var canBecomeKeyView: Bool { false }

    /// 每段文字各有自己的选区，转到别处时清掉，避免同时留下好几处。
    override func resignFirstResponder() -> Bool {
        guard super.resignFirstResponder() else { return false }
        setSelectedRange(NSRange(location: selectedRange().location, length: 0))
        return true
    }

    // MARK: 显示

    func show(_ display: Display, boxes: [CGRect]) {
        guard display != self.display, let storage = textStorage else { return }
        // 只有样式变化时保留选区。
        let selection = self.display?.content == display.content ? selectedRange() : NSRange(location: 0, length: 0)
        self.display = display
        blanks = display.content.blanks.map { _ in BlankAttachment() }
        for (blank, box) in zip(blanks, boxes) { blank.box = box }
        storage.setAttributedString(styled(display))
        setSelectedRange(selection)
    }

    func updateBlanks(_ boxes: [CGRect]) {
        for (blank, box) in zip(blanks, boxes) { blank.box = box }
        layoutManager?.invalidateLayout(forCharacterRange: NSRange(location: 0, length: textStorage?.length ?? 0), actualCharacterRange: nil)
        needsDisplay = true
    }

    private func styled(_ display: Display) -> NSAttributedString {
        let text = display.metrics.attributed(display.content, blanks: blanks)
        let whole = NSRange(location: 0, length: text.length)
        text.addAttribute(.foregroundColor, value: display.theme?.nsColor(\.text) ?? (display.isSecondary ? .secondaryLabelColor : .labelColor), range: whole)
        for mark in display.marks {
            // 题库更新后文字可能变短，超出的部分忽略。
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

    // MARK: 操作

    /// `super.mouseDown` 在松开鼠标后才返回，此时选区已确定。
    override func mouseDown(with event: NSEvent) {
        super.mouseDown(with: event)
        let selection = selectedRange()
        if selection.length > 0 {
            if annotations != nil { showActions(for: selection) }
        } else if let onClick {
            onClick()
        } else if let mark = mark(at: event) {
            showActions(for: mark)
        }
    }

    override func menu(for event: NSEvent) -> NSMenu? {
        let menu = super.menu(for: event)
        guard annotations != nil else { return menu }
        var items: [NSMenuItem] = []
        if selectedRange().length > 0 { items.append(NSMenuItem(title: theme == nil ? "高亮" : "Highlight", action: #selector(highlightSelection), keyEquivalent: "")) }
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
        if let id = item.representedObject as? PersistentIdentifier { annotations?.delete(id) }
    }

    private func add(_ range: NSRange, note: String?) {
        guard let display else { return }
        annotations?.add(anchor, range, display.content, note)
    }

    private func deleteTitle(for marks: [AnnotationMark]) -> String {
        let hasNote = marks.contains { $0.note != nil }
        return theme == nil ? (hasNote ? "删除笔记" : "取消高亮") : (hasNote ? "Delete\nNote" : "Delete\nHighlight")
    }

    private func mark(at event: NSEvent) -> AnnotationMark? {
        guard let layoutManager, let textContainer, textStorage?.length ?? 0 > 0 else { return nil }
        let point = convert(event.locationInWindow, from: nil)
        let glyph = layoutManager.glyphIndex(for: point, in: textContainer)
        guard layoutManager.boundingRect(forGlyphRange: NSRange(location: glyph, length: 1), in: textContainer).contains(point) else { return nil }
        let character = layoutManager.characterIndexForGlyph(at: glyph)
        return marks.last { NSLocationInRange(character, $0.range) }
    }

    // MARK: 弹出面板

    private func showActions(for selection: NSRange) {
        let anchor = lineRect(for: selection)
        let touched = marks.filter { NSIntersectionRange($0.range, selection).length > 0 }
        let add = { [weak self] (note: String?) in
            self?.popover?.close()
            self?.add(selection, note: note)
            self?.setSelectedRange(NSRange(location: selection.location, length: 0))
        }
        let isEnglish = theme != nil
        var items: [AnnotationMenu.Item] = [
            .init(id: "annotate-note", title: isEnglish ? "Note" : "笔记", symbol: isEnglish ? "quote.bubble.fill" : "square.and.pencil") { [weak self] in
                // 机考界面在右侧面板中写笔记。
                if isEnglish { add("") } else { self?.present(NoteEditor(note: "", onSave: add, onDelete: nil), at: anchor) }
            },
            .init(id: "annotate-highlight", title: isEnglish ? "Highlight" : "高亮", symbol: "highlighter") { add(nil) },
        ]
        // 选项中的文字点一下是选择答案，已有的批注在这里删除。
        if !touched.isEmpty {
            items.append(.init(id: "annotate-delete", title: deleteTitle(for: touched), symbol: "trash") { [weak self] in
                self?.popover?.close()
                for mark in touched { self?.annotations?.delete(mark.id) }
            })
        }
        present(AnnotationMenu(items: items, theme: theme), at: anchor)
    }

    private func showActions(for mark: AnnotationMark) {
        let anchor = lineRect(for: mark.range)
        let delete = { [weak self] in
            self?.popover?.close()
            self?.annotations?.delete(mark.id)
        }
        let edit = { [weak self] in
            self?.present(NoteEditor(note: mark.note ?? "", onSave: { note in
                self?.popover?.close()
                self?.annotations?.update(mark.id, note)
            }, onDelete: delete), at: anchor)
        }
        if theme != nil {
            if mark.note != nil { return annotations?.open(mark.id) ?? () }
            present(AnnotationMenu(items: [.init(id: "annotate-delete", title: deleteTitle(for: [mark]), symbol: "trash", action: delete)], theme: theme), at: anchor)
        } else if mark.note != nil {
            edit()
        } else {
            present(AnnotationMenu(items: [
                .init(id: "annotate-note", title: "笔记", symbol: "square.and.pencil") { edit() },
                .init(id: "annotate-delete", title: deleteTitle(for: [mark]), symbol: "trash", action: delete),
            ], theme: nil), at: anchor)
        }
    }

    private func present(_ content: some View, at anchor: NSRect) {
        popover?.close()
        let popover = AnnotationPopover()
        self.popover = popover
        popover.show(content, below: anchor, in: self, appearance: theme.flatMap { NSAppearance(named: $0.colorScheme == .dark ? .darkAqua : .aqua) })
    }

    /// 选区可能跨多行。取离鼠标最近的一行，并以鼠标的水平位置为准，让面板紧挨着松开鼠标的地方。
    private func lineRect(for range: NSRange) -> NSRect {
        guard let layoutManager, let textContainer, let window else { return .zero }
        let glyphs = layoutManager.glyphRange(forCharacterRange: range, actualCharacterRange: nil)
        var lines: [NSRect] = []
        layoutManager.enumerateEnclosingRects(forGlyphRange: glyphs, withinSelectedGlyphRange: NSRange(location: NSNotFound, length: 0), in: textContainer) { rect, _ in lines.append(rect) }
        let mouse = convert(window.mouseLocationOutsideOfEventStream, from: nil)
        guard let line = lines.min(by: { abs($0.midY - mouse.y) < abs($1.midY - mouse.y) }) else { return .zero }
        let x = min(max(mouse.x, line.minX), line.maxX)
        return NSRect(x: x - 1, y: line.minY, width: 2, height: line.height)
    }
}
