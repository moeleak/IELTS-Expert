import Foundation

/// A dotted version such as `1.2.0`, `v1.10` or `2026.12.22`, compared numerically.
public struct SemanticVersion: Comparable, Hashable, Sendable, CustomStringConvertible {
    private let parts: [Int]
    public let description: String

    public init?(_ string: String) {
        let trimmed = string.trimmingCharacters(in: .whitespacesAndNewlines)
        let body = trimmed.first == "v" || trimmed.first == "V" ? String(trimmed.dropFirst()) : trimmed
        let pieces = body.split(separator: ".", omittingEmptySubsequences: false)
        let numbers = pieces.compactMap { $0.allSatisfy(\.isASCIIDigit) ? Int($0) : nil }
        guard !pieces.isEmpty, numbers.count == pieces.count else { return nil }
        // Trailing zeros don't matter: 1.2 equals 1.2.0.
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
