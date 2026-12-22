nonisolated enum WordCounter {
    /// A word is a run between spaces with at least one letter or digit, which is how the exam counts.
    static func count(_ text: String) -> Int {
        text.split(whereSeparator: \.isWhitespace).count { $0.contains { $0.isLetter || $0.isNumber } }
    }
}
