import AppKit
import IELTSCore
import SwiftUI

nonisolated extension TextContent {
    var blanks: [(number: Int, location: Int)] {
        parts.compactMap { part in
            if case .blank(let number) = part.inline { (number, part.span.start) } else { nil }
        }
    }
}

/// The styling that determines how much room text takes. Colours and highlights don't affect layout and are not part of it.
nonisolated struct TextMetrics: Equatable, Sendable {
    var isArial: Bool
    var points: CGFloat
    var isBold: Bool
    var lineSpacing: CGFloat
    var isCentered: Bool

    func font(_ style: InlineStyle? = nil) -> NSFont {
        let isBold = isBold || style?.bold == true
        var font = NSFont.systemFont(ofSize: points, weight: isBold ? .bold : .regular)
        if isArial, let arial = NSFont(name: isBold ? "Arial-BoldMT" : "ArialMT", size: points) { font = arial }
        guard style?.italic == true else { return font }
        return NSFont(descriptor: font.fontDescriptor.withSymbolicTraits(isBold ? [.italic, .bold] : .italic), size: points) ?? font
    }

    func attributed(_ content: TextContent, blanks: [BlankAttachment]) -> NSMutableAttributedString {
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = lineSpacing
        paragraph.alignment = isCentered ? .center : .natural
        let result = NSMutableAttributedString(string: content.text, attributes: [.font: font(), .paragraphStyle: paragraph])
        for part in content.parts {
            guard case .text(_, let style) = part.inline, style.bold || style.italic || style.underline else { continue }
            result.addAttribute(.font, value: font(style), range: part.span.range)
            if style.underline { result.addAttribute(.underlineStyle, value: NSUnderlineStyle.single.rawValue, range: part.span.range) }
        }
        for (blank, attachment) in zip(content.blanks, blanks) { result.addAttribute(.attachment, value: attachment, range: NSRange(location: blank.location, length: 1)) }
        return result
    }
}

/// Reserves room for a blank. The blank itself is a SwiftUI view placed on top.
nonisolated final class BlankAttachment: NSTextAttachment {
    /// Relative to the baseline.
    var box = CGRect.zero

    /// The default cell ignores the bounds below.
    override var attachmentCell: (any NSTextAttachmentCellProtocol)? {
        get { nil }
        set {}
    }

    override func attachmentBounds(for textContainer: NSTextContainer?, proposedLineFragment lineFragment: CGRect, glyphPosition position: CGPoint, characterIndex charIndex: Int) -> CGRect { box }

    override func image(forBounds imageBounds: CGRect, textContainer: NSTextContainer?, characterIndex charIndex: Int) -> NSImage? { nil }
}

/// Measures with its own layout objects, leaving the displayed text alone. SwiftUI may call layouts on a background thread, hence the lock.
nonisolated final class TextEngine: @unchecked Sendable {
    struct Placement {
        var size = CGSize.zero
        var baseline: CGFloat = 0
        /// The top-left corner of each blank.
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

    /// The blank sizes currently on screen.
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
            // An attachment is positioned by its bottom-left corner.
            let corner = manager.location(forGlyphAt: glyph)
            result.blanks.append(CGPoint(x: line.minX + corner.x, y: line.minY + corner.y - box.height))
        }
        result.baseline = manager.location(forGlyphAt: 0).y
        if content?.blanks.first?.location == 0, let box = boxes.first { result.baseline += box.minY }
        return result
    }

    /// Lays out the displayed text again when a blank changes size.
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

/// The first subview is the text; the others are the blanks in order.
nonisolated struct InlineTextLayout: Layout {
    let engine: TextEngine
    let content: TextContent
    let metrics: TextMetrics

    private func width(_ proposal: ProposedViewSize) -> CGFloat { min(max(proposal.width ?? 100_000, 24), 100_000) }

    /// Derives the attachment positions from the size and baseline of each blank.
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
