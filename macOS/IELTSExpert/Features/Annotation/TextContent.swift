import Foundation
import IELTSPackKit

/// A piece of annotatable text: the joined string, the style of its runs, and its blanks.
/// Each blank takes one character, so annotation ranges don't change when questions are answered.
nonisolated struct TextContent: Equatable, Sendable {
    nonisolated struct Run: Equatable, Sendable {
        var range: NSRange
        var style: Inline.Style
    }

    nonisolated struct Blank: Equatable, Sendable {
        var number: Int
        var location: Int
    }

    static let blankCharacter = "\u{FFFC}"

    private(set) var text = ""
    private(set) var runs: [Run] = []
    private(set) var blanks: [Blank] = []

    init(_ text: String) { append(text, style: []) }

    init(_ inlines: [Inline]) {
        for inline in inlines {
            switch inline {
            case .text(let text, let style): append(text, style: style)
            case .lineBreak: append("\n", style: [])
            case .blank(let number):
                blanks.append(Blank(number: number, location: length))
                text += Self.blankCharacter
            }
        }
    }

    var length: Int { text.utf16.count }

    /// The selected text, with blanks written as underscores.
    func quote(_ range: NSRange) -> String {
        let whole = text as NSString
        return whole.substring(with: NSIntersectionRange(range, NSRange(location: 0, length: whole.length)))
            .replacingOccurrences(of: Self.blankCharacter, with: "____")
            .replacingOccurrences(of: "\n", with: " ")
    }

    private mutating func append(_ string: String, style: Inline.Style) {
        guard !string.isEmpty else { return }
        if !style.isEmpty { runs.append(Run(range: NSRange(location: length, length: string.utf16.count), style: style)) }
        text += string
    }
}
