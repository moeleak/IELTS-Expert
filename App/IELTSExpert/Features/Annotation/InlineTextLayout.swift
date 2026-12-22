import AppKit
import IELTSPackKit
import SwiftUI

/// 决定文字占多大地方的样式。颜色和高亮不影响排版，不在这里。
nonisolated struct TextMetrics: Equatable, Sendable {
    var isArial: Bool
    var points: CGFloat
    var isBold: Bool
    var lineSpacing: CGFloat
    var isCentered: Bool

    func font(_ style: Inline.Style = []) -> NSFont {
        let isBold = isBold || style.contains(.bold)
        var font = NSFont.systemFont(ofSize: points, weight: isBold ? .bold : .regular)
        if isArial, let arial = NSFont(name: isBold ? "Arial-BoldMT" : "ArialMT", size: points) { font = arial }
        guard style.contains(.italic) else { return font }
        return NSFont(descriptor: font.fontDescriptor.withSymbolicTraits(isBold ? [.italic, .bold] : .italic), size: points) ?? font
    }

    func attributed(_ content: TextContent, blanks: [BlankAttachment]) -> NSMutableAttributedString {
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = lineSpacing
        paragraph.alignment = isCentered ? .center : .natural
        let result = NSMutableAttributedString(string: content.text, attributes: [.font: font(), .paragraphStyle: paragraph])
        for run in content.runs {
            result.addAttribute(.font, value: font(run.style), range: run.range)
            if run.style.contains(.underline) { result.addAttribute(.underlineStyle, value: NSUnderlineStyle.single.rawValue, range: run.range) }
        }
        for (blank, attachment) in zip(content.blanks, blanks) { result.addAttribute(.attachment, value: attachment, range: NSRange(location: blank.location, length: 1)) }
        return result
    }
}

/// 为填空位留出位置。填空框本身是盖在上面的 SwiftUI 视图。
nonisolated final class BlankAttachment: NSTextAttachment {
    /// 以基线为原点。
    var box = CGRect.zero

    /// 默认的单元会忽略下面的尺寸。
    override var attachmentCell: (any NSTextAttachmentCellProtocol)? {
        get { nil }
        set {}
    }

    override func attachmentBounds(for textContainer: NSTextContainer?, proposedLineFragment lineFragment: CGRect, glyphPosition position: CGPoint, characterIndex charIndex: Int) -> CGRect { box }

    override func image(forBounds imageBounds: CGRect, textContainer: NSTextContainer?, characterIndex charIndex: Int) -> NSImage? { nil }
}

/// 用独立的排版对象测量，不影响正在显示的文字。SwiftUI 可能在后台线程调用布局，因此加锁。
nonisolated final class TextEngine: @unchecked Sendable {
    struct Placement {
        var size = CGSize.zero
        var baseline: CGFloat = 0
        /// 各填空位的左上角。
        var blanks: [CGPoint] = []
    }

    private struct Key: Hashable {
        var width: CGFloat
        var boxes: [CGRect]
    }

    private let lock = NSLock()
    private let storage = NSTextStorage()
    private let manager = NSLayoutManager()
    private let container = NSTextContainer()
    private var content: TextContent?
    private var metrics: TextMetrics?
    private var attachments: [BlankAttachment] = []
    private var cache: [Key: Placement] = [:]
    private var shownBoxes: [CGRect] = []
    @MainActor weak var view: AnnotatedTextView?

    init() {
        container.lineFragmentPadding = 0
        manager.addTextContainer(container)
        storage.addLayoutManager(manager)
    }

    /// 正在显示的填空位尺寸。
    var boxes: [CGRect] { lock.withLock { shownBoxes } }

    func place(_ content: TextContent, metrics: TextMetrics, width: CGFloat, boxes: [CGRect]) -> Placement {
        lock.withLock {
            if content != self.content || metrics != self.metrics {
                self.content = content
                self.metrics = metrics
                attachments = content.blanks.map { _ in BlankAttachment() }
                storage.setAttributedString(metrics.attributed(content, blanks: attachments))
                cache = [:]
            }
            let key = Key(width: width, boxes: boxes)
            if let known = cache[key] { return known }
            for (attachment, box) in zip(attachments, boxes) { attachment.box = box }
            container.size = CGSize(width: width, height: 1_000_000)
            manager.invalidateLayout(forCharacterRange: NSRange(location: 0, length: storage.length), actualCharacterRange: nil)
            manager.ensureLayout(for: container)
            let placement = measure(boxes, fallback: metrics.font())
            if cache.count > 16 { cache = [:] }
            cache[key] = placement
            return placement
        }
    }

    private func measure(_ boxes: [CGRect], fallback: NSFont) -> Placement {
        guard storage.length > 0 else { return Placement(size: CGSize(width: 0, height: ceil(fallback.ascender - fallback.descender)), baseline: fallback.ascender) }
        let used = manager.usedRect(for: container)
        var result = Placement(size: CGSize(width: ceil(used.width), height: ceil(used.height)))
        for (blank, box) in zip(content?.blanks ?? [], boxes) {
            let glyph = manager.glyphIndexForCharacter(at: blank.location)
            let line = manager.lineFragmentRect(forGlyphAt: glyph, effectiveRange: nil)
            // 附件的坐标是左下角。
            let corner = manager.location(forGlyphAt: glyph)
            result.blanks.append(CGPoint(x: line.minX + corner.x, y: line.minY + corner.y - box.height))
        }
        result.baseline = manager.location(forGlyphAt: 0).y
        if content?.blanks.first?.location == 0, let box = boxes.first { result.baseline += box.minY }
        return result
    }

    /// 填空位尺寸变化时，让正在显示的文字重新排版。
    func show(_ boxes: [CGRect]) {
        let isChanged = lock.withLock {
            defer { shownBoxes = boxes }
            return shownBoxes != boxes
        }
        guard isChanged else { return }
        if Thread.isMainThread {
            MainActor.assumeIsolated { view?.updateBlanks(boxes) }
        } else {
            Task { @MainActor in self.view?.updateBlanks(self.boxes) }
        }
    }
}

/// 第一个子视图是文字，其余依次是填空框。
nonisolated struct InlineTextLayout: Layout {
    let engine: TextEngine
    let content: TextContent
    let metrics: TextMetrics

    private func width(_ proposal: ProposedViewSize) -> CGFloat { min(max(proposal.width ?? 100_000, 24), 100_000) }

    /// 按填空框自己的大小和基线算出附件的位置。
    private func boxes(_ subviews: Subviews, width: CGFloat) -> [CGRect] {
        subviews.dropFirst().map { subview in
            let ideal = subview.dimensions(in: .unspecified).width
            let dimensions = subview.dimensions(in: ProposedViewSize(width: min(ideal, width), height: nil))
            return CGRect(x: 0, y: dimensions[.firstTextBaseline] - dimensions.height, width: dimensions.width, height: dimensions.height)
        }
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = width(proposal)
        return engine.place(content, metrics: metrics, width: width, boxes: boxes(subviews, width: width)).size
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let boxes = boxes(subviews, width: bounds.width)
        let placement = engine.place(content, metrics: metrics, width: bounds.width, boxes: boxes)
        engine.show(boxes)
        subviews.first?.place(at: bounds.origin, proposal: ProposedViewSize(bounds.size))
        for (index, corner) in placement.blanks.enumerated() where index + 1 < subviews.count {
            subviews[index + 1].place(at: CGPoint(x: bounds.minX + corner.x, y: bounds.minY + corner.y), proposal: ProposedViewSize(boxes[index].size))
        }
    }

    func explicitAlignment(of guide: VerticalAlignment, in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGFloat? {
        guard guide == .firstTextBaseline else { return nil }
        return engine.place(content, metrics: metrics, width: bounds.width, boxes: boxes(subviews, width: bounds.width)).baseline
    }
}
