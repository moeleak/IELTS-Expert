import Foundation

/// `1.2.0`、`v1.10` 或 `2026.12.22` 这类以点分隔的版本号，按数值比较。
public struct SemanticVersion: Comparable, Hashable, Sendable, CustomStringConvertible {
    private let parts: [Int]
    public let description: String

    public init?(_ string: String) {
        let trimmed = string.trimmingCharacters(in: .whitespacesAndNewlines)
        let body = trimmed.first == "v" || trimmed.first == "V" ? String(trimmed.dropFirst()) : trimmed
        let pieces = body.split(separator: ".", omittingEmptySubsequences: false)
        let numbers = pieces.compactMap { $0.allSatisfy(\.isASCIIDigit) ? Int($0) : nil }
        guard !pieces.isEmpty, numbers.count == pieces.count else { return nil }
        // 末尾的 0 不影响大小：1.2 与 1.2.0 相同。
        parts = Array(numbers.reversed().drop { $0 == 0 }.reversed())
        description = body
    }

    public static func == (a: Self, b: Self) -> Bool { a.parts == b.parts }
    public func hash(into hasher: inout Hasher) { hasher.combine(parts) }

    public static func < (a: Self, b: Self) -> Bool { a.parts.lexicographicallyPrecedes(b.parts) }
}

extension Character {
    fileprivate var isASCIIDigit: Bool { isASCII && isNumber }
}
