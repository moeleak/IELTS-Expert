import Foundation

public enum AnswerMatcher {
    /// 忽略大小写、首尾与连续空白、弯直引号和长短横线，以及数字里的千位逗号。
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
