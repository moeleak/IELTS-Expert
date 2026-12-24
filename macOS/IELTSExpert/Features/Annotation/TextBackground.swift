import AppKit

/// Draws what is behind selected and marked text: as tall as the letters, and in each line only as wide as the text.
/// NSLayoutManager also covers the space between the lines, and its selection reaches the edge of the column.
nonisolated final class TextBackgroundLayoutManager: NSLayoutManager {
    /// White letters would run into a white page without it.
    private static let margin: CGFloat = 1

    /// Where the text begins in the view.
    private var origin = CGPoint.zero

    override func drawBackground(forGlyphRange glyphsToShow: NSRange, at origin: NSPoint) {
        self.origin = origin
        super.drawBackground(forGlyphRange: glyphsToShow, at: origin)
    }

    /// Text attributes and the selection both end up here.
    override func fillBackgroundRectArray(_ rectArray: UnsafePointer<NSRect>, count rectCount: Int, forCharacterRange charRange: NSRange, color: NSColor) {
        guard let context = NSGraphicsContext.current?.cgContext else { return }
        color.setFill()
        for rect in rects(forCharacterRange: charRange) {
            // Whole pixels, and equally many in each line.
            let pixels = context.convertToDeviceSpace(rect.offsetBy(dx: origin.x, dy: origin.y))
            let whole = CGRect(x: pixels.minX.rounded(), y: pixels.minY.rounded(), width: pixels.width.rounded(), height: pixels.height.rounded())
            context.convertToUserSpace(whole).fill(using: .sourceOver)
        }
    }

    /// One for each line, relative to the text container.
    private func rects(forCharacterRange range: NSRange) -> [CGRect] {
        guard let storage = textStorage, range.length > 0 else { return [] }
        let text = storage.string as NSString
        var rects: [CGRect] = []
        enumerateLineFragments(forGlyphRange: glyphRange(forCharacterRange: range, actualCharacterRange: nil)) { fragment, _, container, glyphs, _ in
            let line = self.characterRange(forGlyphRange: glyphs, actualGlyphRange: nil)
            // The space at which a line breaks belongs to neither line.
            let last = text.rangeOfCharacter(from: .whitespacesAndNewlines.inverted, options: .backwards, range: line)
            guard last.location != NSNotFound else { return }
            let part = NSIntersectionRange(range, NSRange(location: line.location, length: NSMaxRange(last) - line.location))
            guard part.length > 0 else { return }
            let width = self.boundingRect(forGlyphRange: self.glyphRange(forCharacterRange: part, actualCharacterRange: nil), in: container)
            // Blanks have their own height.
            let letter = text.rangeOfCharacter(from: CharacterSet(charactersIn: "\u{FFFC}").inverted, range: line)
            let glyph = letter.location == NSNotFound ? glyphs.location : self.glyphIndexForCharacter(at: letter.location)
            let baseline = fragment.minY + self.location(forGlyphAt: glyph).y
            let letters = Self.letters(of: text.substring(with: part), in: storage.attribute(.font, at: line.location, effectiveRange: nil) as? NSFont ?? .systemFont(ofSize: NSFont.systemFontSize))
            rects.append(CGRect(x: width.minX, y: baseline - letters.upperBound - Self.margin, width: width.width, height: letters.upperBound - letters.lowerBound + 2 * Self.margin))
        }
        return rects
    }

    /// From the lowest to the highest point of letters like p and d, relative to the baseline.
    private static func letters(of text: String, in font: NSFont) -> ClosedRange<CGFloat> {
        let font = font as CTFont
        func bounds(_ text: String) -> CGRect {
            let characters = Array(text.utf16)
            var glyphs = [CGGlyph](repeating: 0, count: characters.count)
            CTFontGetGlyphsForCharacters(font, characters, &glyphs, characters.count)
            return CTFontGetBoundingRectsForGlyphs(font, .default, glyphs, nil, glyphs.count)
        }
        let usual = bounds("bdfhklgjpqy")
        // Capitals with an accent are clearly taller. A digit or a bracket shouldn't change the height.
        let top = bounds(text).maxY
        return usual.minY...(top > usual.maxY + CTFontGetSize(font) * 0.1 ? top : usual.maxY)
    }
}
