import IELTSPackKit
import SwiftUI

extension [Inline] {
    /// Rich text without the blanks.
    var attributed: AttributedString {
        reduce(into: AttributedString()) { result, inline in
            switch inline {
            case .text(let text, let style): result += AttributedString(text, style: style)
            case .lineBreak: result += AttributedString("\n")
            case .blank: break
            }
        }
    }
}

extension AttributedString {
    fileprivate init(_ text: String, style: Inline.Style) {
        self.init(text)
        var intent: InlinePresentationIntent = []
        if style.contains(.bold) { intent.insert(.stronglyEmphasized) }
        if style.contains(.italic) { intent.insert(.emphasized) }
        if !intent.isEmpty { self.inlinePresentationIntent = intent }
        if style.contains(.underline) { self.underlineStyle = .single }
    }
}

/// The content of a question. `blank` provides the view for each blank.
struct BlocksView<Blank: View>: View {
    @Environment(\.examTheme) private var theme
    let blocks: [Block]
    /// Prefix of the positions used for annotations.
    let anchor: String
    var isBold = false
    @ViewBuilder let blank: (Int) -> Blank

    var body: some View {
        VStack(alignment: .leading, spacing: theme == nil ? 8 : 12) {
            ForEach(Array(blocks.enumerated()), id: \.offset) { index, block in
                let anchor = "\(anchor)/\(index)"
                switch block {
                case .text(let text): TextBlockView(text: text, anchor: anchor, isBold: isBold, blank: blank)
                case .table(let table): AnyView(BlockTable(table: table, anchor: anchor, blank: blank))
                case .box(let blocks):
                    AnyView(BlocksView(blocks: blocks, anchor: anchor, isBold: isBold, blank: blank))
                        .padding(12)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .overlay { if let theme { Rectangle().strokeBorder(theme[\.text]) } else { RoundedRectangle(cornerRadius: 8).strokeBorder(.separator) } }
                }
            }
        }
    }
}

private struct TextBlockView<Blank: View>: View {
    @Environment(\.examTheme) private var theme
    let text: Block.TextBlock
    let anchor: String
    let isBold: Bool
    let blank: (Int) -> Blank

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            if let bullet = text.bullet { Text(bullet).foregroundStyle(theme == nil ? AnyShapeStyle(.secondary) : AnyShapeStyle(.primary)) }
            AnnotatedText(content: TextContent(text.inlines), anchor: anchor, style: TextStyle(isBold: isBold, isCentered: text.centered), blank: blank)
        }
        .frame(maxWidth: text.centered ? .infinity : nil, alignment: text.centered ? .center : .leading)
        .padding(.leading, CGFloat(text.indent) * 20)
    }
}

/// Mixes text and blanks: text is split into words that wrap together with the fields.
struct InlineFlow<Blank: View>: View {
    let inlines: [Inline]
    var centered = false
    @ViewBuilder let blank: (Int) -> Blank

    var body: some View {
        FlowLayout(alignment: centered ? .center : .leading) {
            ForEach(Array(InlineToken.tokens(from: inlines).enumerated()), id: \.offset) { _, token in
                Group {
                    switch token.content {
                    case .word(let text, let style): Text(AttributedString(text, style: style))
                    case .blank(let number): blank(number)
                    }
                }
                .layoutValue(key: FlowLayout.SpaceAfter.self, value: token.hasSpaceAfter ? 4 : 0)
                .layoutValue(key: FlowLayout.BreakAfter.self, value: token.breaksAfter)
            }
        }
    }
}

nonisolated struct InlineToken: Equatable {
    nonisolated enum Content: Equatable {
        case word(String, Inline.Style)
        case blank(Int)
    }

    var content: Content
    var hasSpaceAfter = false
    var breaksAfter = false

    static func tokens(from inlines: [Inline]) -> [InlineToken] {
        var tokens: [InlineToken] = []
        for inline in inlines {
            switch inline {
            case .blank(let number): tokens.append(InlineToken(content: .blank(number)))
            case .lineBreak:
                if !tokens.isEmpty { tokens[tokens.count - 1].breaksAfter = true }
            case .text(let text, let style):
                if text.first == " ", !tokens.isEmpty { tokens[tokens.count - 1].hasSpaceAfter = true }
                let words = text.split(separator: " ")
                for word in words { tokens.append(InlineToken(content: .word(String(word), style), hasSpaceAfter: true)) }
                if !words.isEmpty, text.last != " " { tokens[tokens.count - 1].hasSpaceAfter = false }
            }
        }
        return tokens
    }
}
