import Foundation

/// Inline content: styled text, a line break, or a blank.
public enum Inline: Hashable, Sendable {
    case text(String, Style = [])
    case lineBreak
    case blank(Int)

    public struct Style: OptionSet, Hashable, Sendable {
        public let rawValue: Int
        public init(rawValue: Int) { self.rawValue = rawValue }
        public static let bold = Style(rawValue: 1)
        public static let italic = Style(rawValue: 2)
        public static let underline = Style(rawValue: 4)
    }
}

/// As JSON: `{"text":"…","style":1}`, `{"blank":3}`, `{"break":true}`.
extension Inline: Codable {
    private enum Key: String, CodingKey { case text, style, blank, lineBreak = "break" }

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: Key.self)
        if let number = try c.decodeIfPresent(Int.self, forKey: .blank) {
            self = .blank(number)
        } else if let text = try c.decodeIfPresent(String.self, forKey: .text) {
            self = .text(text, Style(rawValue: try c.decodeIfPresent(Int.self, forKey: .style) ?? 0))
        } else if c.contains(.lineBreak) {
            self = .lineBreak
        } else {
            throw DecodingError.dataCorrupted(.init(codingPath: decoder.codingPath, debugDescription: "unknown inline content"))
        }
    }

    public func encode(to encoder: any Encoder) throws {
        var c = encoder.container(keyedBy: Key.self)
        switch self {
        case .text(let text, let style):
            try c.encode(text, forKey: .text)
            if !style.isEmpty { try c.encode(style.rawValue, forKey: .style) }
        case .lineBreak: try c.encode(true, forKey: .lineBreak)
        case .blank(let number): try c.encode(number, forKey: .blank)
        }
    }
}

public enum Block: Hashable, Sendable {
    case text(TextBlock)
    case table(Table)
    /// A bordered box of a flow chart.
    case box([Block])

    public struct TextBlock: Codable, Hashable, Sendable {
        public var inlines: [Inline]
        public var centered: Bool
        public var indent: Int
        public var bullet: String?

        public init(_ inlines: [Inline], centered: Bool = false, indent: Int = 0, bullet: String? = nil) {
            self.inlines = inlines
            self.centered = centered
            self.indent = indent
            self.bullet = bullet
        }
    }

    public struct Table: Codable, Hashable, Sendable {
        public var bordered: Bool
        public var rows: [[Cell]]
        public init(bordered: Bool, rows: [[Cell]]) {
            self.bordered = bordered
            self.rows = rows
        }
    }

    public struct Cell: Codable, Hashable, Sendable {
        public var blocks: [Block]
        public var isHeader: Bool
        public var columnSpan: Int
        public var rowSpan: Int
        public init(blocks: [Block], isHeader: Bool = false, columnSpan: Int = 1, rowSpan: Int = 1) {
            self.blocks = blocks
            self.isHeader = isHeader
            self.columnSpan = columnSpan
            self.rowSpan = rowSpan
        }
    }
}

extension Block: Codable {
    private enum Key: String, CodingKey { case text, table, box }

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: Key.self)
        if let text = try c.decodeIfPresent(TextBlock.self, forKey: .text) {
            self = .text(text)
        } else if let table = try c.decodeIfPresent(Table.self, forKey: .table) {
            self = .table(table)
        } else {
            self = .box(try c.decode([Block].self, forKey: .box))
        }
    }

    public func encode(to encoder: any Encoder) throws {
        var c = encoder.container(keyedBy: Key.self)
        switch self {
        case .text(let text): try c.encode(text, forKey: .text)
        case .table(let table): try c.encode(table, forKey: .table)
        case .box(let blocks): try c.encode(blocks, forKey: .box)
        }
    }
}

extension [Inline] {
    public var plainText: String {
        map {
            switch $0 {
            case .text(let text, _): text
            case .lineBreak: "\n"
            case .blank: "____"
            }
        }.joined()
    }

    public var blanks: [Int] {
        compactMap { if case .blank(let number) = $0 { number } else { nil } }
    }
}

extension [Block] {
    /// The numbers of all blanks in reading order.
    public var blanks: [Int] {
        flatMap { block -> [Int] in
            switch block {
            case .text(let text): text.inlines.blanks
            case .table(let table): table.rows.flatMap { $0.flatMap(\.blocks.blanks) }
            case .box(let blocks): blocks.blanks
            }
        }
    }
}
