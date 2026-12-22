import Foundation
import IELTSPackKit

/// Converts question HTML into `Block`s. Borderless single-column tables are only used for layout and become plain paragraphs.
struct HTMLConverter {
    private(set) var unknownTags: Set<String> = []
    private(set) var unknownEntities: Set<String> = []

    private static let containers: Set<String> = ["html", "body", "tbody", "thead", "tfoot", "section", "ul", "ol"]
    private static let blockTags: Set<String> = ["div", "p", "li", "table", "h1", "h2", "h3", "h4"]
    private static let inlineTags: Set<String> = ["span", "strong", "b", "em", "i", "u", "font", "sup", "sub", "a"]
    private static let ignored: Set<String> = ["head", "title", "style", "script", "meta", "col", "colgroup", "link", "hr"]

    private struct Context {
        var style: Inline.Style = []
        var centered = false
        var indent = 0

        func entering(_ element: HTMLElement) -> Context {
            var context = self
            let css = element.style
            if ["strong", "b", "th", "h1", "h2", "h3", "h4"].contains(element.tag) || ["bold", "600", "700"].contains(css["font-weight"] ?? "") {
                context.style.insert(.bold)
            }
            if ["em", "i"].contains(element.tag) || css["font-style"] == "italic" { context.style.insert(.italic) }
            if element.tag == "u" { context.style.insert(.underline) }
            if let alignment = css["text-align"] { context.centered = alignment == "center" }
            if let padding = css["padding-left"].flatMap({ Double($0.replacingOccurrences(of: "px", with: "")) }), padding >= 20 {
                context.indent += max(1, Int((padding / 30).rounded()))
            }
            return context
        }
    }

    // MARK: Entry points

    mutating func blocks(from html: String) -> [Block] {
        let parsed = HTMLParser.parse(html)
        unknownEntities.formUnion(parsed.unknownEntities)
        return blocks(parsed.nodes, Context())
    }

    /// For single paragraphs such as prompts and instructions.
    mutating func inlines(from html: String) -> [Inline] {
        var result: [Inline] = []
        for case .text(let text) in blocks(from: html) {
            if !result.isEmpty { result.append(.lineBreak) }
            result += text.bullet.map { [.text($0 + " ")] } ?? []
            result += text.inlines
        }
        return result
    }

    // MARK: Blocks

    private mutating func blocks(_ nodes: [HTMLNode], _ context: Context) -> [Block] {
        var result: [Block] = []
        var line: [Inline] = []
        func flush() {
            if let block = Self.textBlock(line, context) { result.append(.text(block)) }
            line = []
        }
        for node in nodes {
            guard case .element(let element) = node, !Self.ignored.contains(element.tag) else {
                if case .text(let text) = node { line.append(.text(text, context.style)) }
                continue
            }
            let inner = context.entering(element)
            if element.tag == "table" {
                flush()
                result += table(element, inner)
            } else if Self.containers.contains(element.tag) {
                flush()
                result += blocks(element.children, inner)
            } else if Self.blockTags.contains(element.tag) {
                flush()
                if element.style["display"] == "flex" {
                    if let block = Self.textBlock(flattened(element.children, inner), inner) { result.append(.text(block)) }
                } else {
                    let content = blocks(element.children, inner)
                    result += Self.isBordered(element) && !content.isEmpty ? [.box(content)] : content
                }
            } else if containsBlock(element) {
                flush()
                result += blocks(element.children, inner)
            } else {
                line += inline(element, context)
            }
        }
        flush()
        return result
    }

    private func containsBlock(_ element: HTMLElement) -> Bool {
        element.children.contains {
            guard case .element(let child) = $0 else { return false }
            return Self.blockTags.contains(child.tag) || containsBlock(child)
        }
    }

    private mutating func inline(_ element: HTMLElement, _ context: Context) -> [Inline] {
        switch element.tag {
        case "br": return [.lineBreak]
        case "input":
            guard let number = element.attributes["placeholder"].flatMap({ Int($0.trimmingCharacters(in: .whitespaces)) }) else {
                unknownTags.insert("input (without a number)")
                return []
            }
            return [.blank(number)]
        default:
            if !Self.inlineTags.contains(element.tag) { unknownTags.insert(element.tag) }
            return flattened(element.children, context.entering(element), separated: false)
        }
    }

    private mutating func flattened(_ nodes: [HTMLNode], _ context: Context, separated: Bool = true) -> [Inline] {
        var result: [Inline] = []
        for node in nodes {
            switch node {
            case .text(let text): result.append(.text(text, context.style))
            case .element(let element) where Self.ignored.contains(element.tag): break
            case .element(let element) where Self.blockTags.contains(element.tag):
                result += flattened(element.children, context.entering(element))
                if separated { result.append(.text(" ")) }
            case .element(let element): result += inline(element, context)
            }
        }
        return result
    }

    // MARK: Tables

    private mutating func table(_ element: HTMLElement, _ context: Context) -> [Block] {
        var rows: [[HTMLElement]] = []
        func collect(_ nodes: [HTMLNode]) {
            for case .element(let child) in nodes {
                if child.tag == "tr" {
                    rows.append(child.children.compactMap {
                        if case .element(let cell) = $0, ["td", "th"].contains(cell.tag) { cell } else { nil }
                    })
                } else if ["tbody", "thead", "tfoot"].contains(child.tag) {
                    collect(child.children)
                }
            }
        }
        collect(element.children)
        rows.removeAll(where: \.isEmpty)

        let bordered = (Int(element.attributes["border"] ?? "0") ?? 0) > 0 || Self.isBordered(element)
        if rows.allSatisfy({ $0.count == 1 }) {
            let content = rows.flatMap { row -> [Block] in
                let inner = blocks(row[0].children, context.entering(row[0]))
                return Self.isBordered(row[0]) && !inner.isEmpty ? [.box(inner)] : inner
            }
            return bordered && !content.isEmpty ? [.box(content)] : content
        }
        let cells = rows.map { row in
            row.map { cell in
                Block.Cell(
                    blocks: blocks(cell.children, context.entering(cell)), isHeader: cell.tag == "th",
                    columnSpan: max(1, Int(cell.attributes["colspan"] ?? "1") ?? 1),
                    rowSpan: max(1, Int(cell.attributes["rowspan"] ?? "1") ?? 1))
            }
        }
        return [.table(.init(bordered: bordered || rows.joined().contains(where: Self.isBordered), rows: cells))]
    }

    private static func isBordered(_ element: HTMLElement) -> Bool {
        guard let border = element.style["border"] else { return false }
        return !border.hasPrefix("0") && !border.contains("none")
    }

    // MARK: Inline cleanup

    private static let bullets: Set<Character> = ["•", "◦", "▪", "○", "·", "●"]

    /// Merges neighbouring text, collapses spaces, and turns leading indents and bullets into attributes.
    private static func textBlock(_ inlines: [Inline], _ context: Context) -> Block.TextBlock? {
        var content = inlines
        var leading = 0.0
        while case .text(let text, let style)? = content.first {
            let trimmed = text.drop { character in
                guard character.isWhitespace else { return false }
                leading += ["\u{2003}": 1, "\u{3000}": 1, "\u{2002}": 0.5, "\u{A0}": 0.25][character] ?? 0
                return true
            }
            if trimmed.isEmpty { content.removeFirst() } else {
                content[0] = .text(String(trimmed), style)
                break
            }
        }

        var bullet: String?
        if case .text(let text, let style)? = content.first, let first = text.first, bullets.contains(first), text.count > 1 || content.count > 1 {
            bullet = String(first)
            content[0] = .text(String(text.dropFirst()), style)
        }

        let merged = normalized(content)
        guard !merged.isEmpty else { return nil }
        var indent = context.indent + Int(leading.rounded())
        if bullet == "◦" || bullet == "○" { indent = max(1, indent) }
        return Block.TextBlock(merged, centered: context.centered, indent: indent, bullet: bullet)
    }

    static func normalized(_ inlines: [Inline]) -> [Inline] {
        var result: [Inline] = []
        var endsWithSpace = true
        for inline in inlines {
            guard case .text(let raw, let style) = inline else {
                if case .lineBreak = inline {
                    trimTrailingSpace(&result)
                    endsWithSpace = true
                } else {
                    endsWithSpace = false
                }
                result.append(inline)
                continue
            }
            var text = ""
            for character in raw where character != "\u{200B}" && character != "\u{FEFF}" {
                if character.isWhitespace {
                    if !endsWithSpace { text.append(" ") }
                    endsWithSpace = true
                } else {
                    text.append(character)
                    endsWithSpace = false
                }
            }
            guard !text.isEmpty else { continue }
            if case .text(let previous, let previousStyle)? = result.last, previousStyle == style || text == " " {
                result[result.count - 1] = .text(previous + text, previousStyle)
            } else {
                result.append(.text(text, style))
            }
        }
        while result.last == .lineBreak { result.removeLast() }
        while result.first == .lineBreak { result.removeFirst() }
        trimTrailingSpace(&result)
        return result
    }

    private static func trimTrailingSpace(_ inlines: inout [Inline]) {
        guard case .text(let text, let style)? = inlines.last, text.hasSuffix(" ") else { return }
        let trimmed = String(text.dropLast())
        if trimmed.isEmpty { inlines.removeLast() } else { inlines[inlines.count - 1] = .text(trimmed, style) }
    }
}
