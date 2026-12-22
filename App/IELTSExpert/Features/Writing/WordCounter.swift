nonisolated enum WordCounter {
    /// 以空白分隔、至少含一个字母或数字的片段算一个词，与考试的计数方式一致。
    static func count(_ text: String) -> Int {
        text.split(whereSeparator: \.isWhitespace).count { $0.contains { $0.isLetter || $0.isNumber } }
    }
}
