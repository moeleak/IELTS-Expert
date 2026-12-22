import Foundation
import IELTSPackKit

/// 一段可批注的文字：拼好的字符串、各部分的样式，以及填空位。
/// 每个填空位在字符串中占一个字符，批注的范围不会因为作答而变化。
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

    /// 选中的原文，填空位写成下划线。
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
