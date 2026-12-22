import Foundation

public enum AnswerMatcher {
    /// Ignores case, surrounding and repeated spaces, curly quotes, dash variants and thousands separators.
    public static func normalize(_ answer: String) -> String {
        var text = answer.lowercased()
        for (from, to) in [("’", "'"), ("‘", "'"), ("“", "\""), ("”", "\""), ("–", "-"), ("—", "-"), ("‑", "-")] {
            text = text.replacingOccurrences(of: from, with: to)
        }
        text = text.replacing(/(\d),(?=\d{3}(?!\d))/) { $0.output.1 }
        return text.split(whereSeparator: \.isWhitespace).joined(separator: " ")
    }

    public static func matches(_ response: String, accepted: [String]) -> Bool {
        let response = normalize(response)
        return !response.isEmpty && accepted.contains { normalize($0) == response }
    }
}
