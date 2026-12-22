import AppKit
import SwiftData
import SwiftUI

/// 一个可选中、可高亮和加笔记的段落。
struct ParagraphText: NSViewRepresentable {
    struct Mark: Equatable {
        var id: PersistentIdentifier
        var range: NSRange
        var note: String?
    }

    let content: ParagraphContent
    let isNote: Bool
    let fontSize: Double
    let marks: [Mark]
    let evidence: NSRange?
    let onAdd: (NSRange, String?) -> Void
    let onUpdate: (PersistentIdentifier, String?) -> Void
    let onDelete: (PersistentIdentifier) -> Void

    func makeCoordinator() -> TextMeasurer { TextMeasurer() }

    func makeNSView(context: Context) -> ParagraphTextView { ParagraphTextView() }

    func updateNSView(_ view: ParagraphTextView, context: Context) {
        view.marks = marks
        view.onAdd = onAdd
        view.onUpdate = onUpdate
        view.onDelete = onDelete
        let styled = styledText
        guard let storage = view.textStorage, !storage.isEqual(to: styled) else { return }
        // 只有样式变化时保留选区。
        let selection = storage.string == styled.string ? view.selectedRange() : NSRange(location: 0, length: 0)
        storage.setAttributedString(styled)
        view.setSelectedRange(selection)
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: ParagraphTextView, context: Context) -> CGSize? {
        let width = proposal.width.map { $0.isFinite ? max($0, 40) : 10_000 } ?? 600
        return context.coordinator.size(of: styledText, width: width)
    }

    private var styledText: NSAttributedString {
        let style = NSMutableParagraphStyle()
        style.lineSpacing = fontSize * 0.35
        let text = NSMutableAttributedString(string: content.text, attributes: [
            .font: NSFont.systemFont(ofSize: fontSize), .foregroundColor: isNote ? NSColor.secondaryLabelColor : NSColor.labelColor, .paragraphStyle: style,
        ])
        let whole = NSRange(location: 0, length: text.length)
        for mark in marks {
            // 题库更新后段落可能变短，超出的部分忽略。
            let range = NSIntersectionRange(mark.range, whole)
            text.addAttribute(.backgroundColor, value: NSColor.systemYellow.withAlphaComponent(0.35), range: range)
            if mark.note != nil {
                text.addAttributes([.underlineStyle: NSUnderlineStyle.thick.rawValue, .underlineColor: NSColor.systemOrange], range: range)
            }
        }
        if let evidence { text.addAttribute(.backgroundColor, value: NSColor.systemGreen.withAlphaComponent(0.3), range: NSIntersectionRange(evidence, whole)) }
        return text
    }
}

/// 用独立的排版对象测量高度，不影响正在显示的文字。
final class TextMeasurer {
    private let storage = NSTextStorage()
    private let manager = NSLayoutManager()
    private let container = NSTextContainer()

    init() {
        container.lineFragmentPadding = 0
        manager.addTextContainer(container)
        storage.addLayoutManager(manager)
    }

    func size(of text: NSAttributedString, width: CGFloat) -> CGSize {
        if !storage.isEqual(to: text) { storage.setAttributedString(text) }
        container.size = CGSize(width: width, height: .greatestFiniteMagnitude)
        manager.ensureLayout(for: container)
        let used = manager.usedRect(for: container)
        return CGSize(width: min(width, ceil(used.width)), height: ceil(used.height))
    }
}

final class ParagraphTextView: NSTextView {
    var marks: [ParagraphText.Mark] = []
    var onAdd: (NSRange, String?) -> Void = { _, _ in }
    var onUpdate: (PersistentIdentifier, String?) -> Void = { _, _ in }
    var onDelete: (PersistentIdentifier) -> Void = { _ in }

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

    /// `super.mouseDown` 在松开鼠标后才返回，此时选区已确定。
    override func mouseDown(with event: NSEvent) {
        super.mouseDown(with: event)
        let selection = selectedRange()
        if selection.length > 0 {
            showEditor(for: selection)
        } else if let mark = mark(at: event) {
            showEditor(for: mark)
        }
    }

    override func menu(for event: NSEvent) -> NSMenu? {
        let menu = super.menu(for: event)
        guard selectedRange().length > 0 else { return menu }
        let item = NSMenuItem(title: "高亮", action: #selector(highlightSelection), keyEquivalent: "")
        item.target = self
        menu?.insertItem(item, at: 0)
        menu?.insertItem(.separator(), at: 1)
        return menu
    }

    @objc private func highlightSelection() {
        let selection = selectedRange()
        if selection.length > 0 { onAdd(selection, nil) }
    }

    private func mark(at event: NSEvent) -> ParagraphText.Mark? {
        guard let layoutManager, let textContainer, textStorage?.length ?? 0 > 0 else { return nil }
        let point = convert(event.locationInWindow, from: nil)
        let glyph = layoutManager.glyphIndex(for: point, in: textContainer)
        guard layoutManager.boundingRect(forGlyphRange: NSRange(location: glyph, length: 1), in: textContainer).contains(point) else { return nil }
        let character = layoutManager.characterIndexForGlyph(at: glyph)
        return marks.last { NSLocationInRange(character, $0.range) }
    }

    private func showEditor(for selection: NSRange) {
        let popover = NSPopover()
        present(popover, at: selection, content: AnnotationEditor(note: nil, onSave: { [weak self, weak popover] note in
            self?.onAdd(selection, note)
            self?.setSelectedRange(NSRange(location: selection.location, length: 0))
            popover?.close()
        }, onDelete: nil))
    }

    private func showEditor(for mark: ParagraphText.Mark) {
        let popover = NSPopover()
        present(popover, at: mark.range, content: AnnotationEditor(note: mark.note ?? "", onSave: { [weak self, weak popover] note in
            self?.onUpdate(mark.id, note)
            popover?.close()
        }, onDelete: { [weak self, weak popover] in
            self?.onDelete(mark.id)
            popover?.close()
        }))
    }

    private func present(_ popover: NSPopover, at range: NSRange, content: AnnotationEditor) {
        guard let layoutManager, let textContainer else { return }
        let glyphs = layoutManager.glyphRange(forCharacterRange: range, actualCharacterRange: nil)
        popover.behavior = .transient
        popover.contentViewController = NSHostingController(rootView: content)
        popover.show(relativeTo: layoutManager.boundingRect(forGlyphRange: glyphs, in: textContainer), of: self, preferredEdge: .minY)
    }
}

/// 选中文字后弹出：高亮，或写一条笔记；点已有高亮时可修改和删除。
private struct AnnotationEditor: View {
    /// nil 表示新选区；空字符串表示已有高亮但没有笔记。
    let note: String?
    let onSave: (String?) -> Void
    let onDelete: (() -> Void)?
    @State private var text: String
    @State private var isWriting: Bool

    init(note: String?, onSave: @escaping (String?) -> Void, onDelete: (() -> Void)?) {
        self.note = note
        self.onSave = onSave
        self.onDelete = onDelete
        _text = State(initialValue: note ?? "")
        _isWriting = State(initialValue: note?.isEmpty == false)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            if isWriting {
                TextEditor(text: $text).font(.body).frame(width: 260, height: 90)
            }
            HStack {
                if let onDelete { Button("删除", systemImage: "trash", role: .destructive, action: onDelete) }
                if isWriting {
                    Spacer()
                    Button("保存") {
                        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
                        onSave(trimmed.isEmpty ? nil : trimmed)
                    }
                    .keyboardShortcut(.return, modifiers: .command)
                } else {
                    if note == nil { Button("高亮", systemImage: "highlighter") { onSave(nil) } }
                    Button("笔记", systemImage: "square.and.pencil") { isWriting = true }
                }
            }
        }
        .padding(12)
    }
}
