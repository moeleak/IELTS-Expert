import Foundation
import IELTSPackKit

/// Cleans recall documents exported from Feishu and pairs English sentences with translations.
enum RecallParser {
    private static let noise: Set<String> = ["登录/注册", "这套题为什么是这样的？什么是机经？", "什么是听力 P4 全词表？"]

    static func parse(_ text: String) -> [RecallDocument.Section] {
        var lines = text.split(whereSeparator: \.isNewline)
            .map { PassageBuilder.collapse($0.replacingOccurrences(of: "\u{FEFF}", with: "")) }
            .filter { !$0.isEmpty && !noise.contains($0) }
        if let first = lines.first, first.hasPrefix("机经") || first.hasPrefix("梗概") { lines.removeFirst() }

        var sections: [(title: String?, lines: [String])] = [(nil, [])]
        for line in lines {
            let key = line.replacingOccurrences(of: " ", with: "")
            if ["答案句+答案词", "翻译", "题目", "答案", "答案句", "答案词"].contains(key) {
                sections.append((key == "答案句+答案词" ? "答案句" : key, []))
            } else {
                sections[sections.count - 1].lines.append(line)
            }
        }
        sections.removeAll { $0.lines.isEmpty }

        var result: [RecallDocument.Section] = []
        for section in sections {
            if section.title == "翻译", let previous = result.last, previous.entries.count == section.lines.count,
               previous.entries.allSatisfy({ $0.chinese == nil }) {
                for (index, line) in section.lines.enumerated() { result[result.count - 1].entries[index].chinese = line }
            } else {
                result.append(.init(title: section.title, entries: paired(section.lines)))
            }
        }
        return result
    }

    /// Summaries alternate between an English and a Chinese paragraph.
    private static func paired(_ lines: [String]) -> [RecallDocument.Entry] {
        var entries: [RecallDocument.Entry] = []
        for line in lines {
            if !isChinese(line) {
                entries.append(.init(english: line, chinese: nil))
            } else if let last = entries.last, last.chinese == nil {
                entries[entries.count - 1].chinese = line
            } else {
                entries.append(.init(english: nil, chinese: line))
            }
        }
        return entries
    }

    static func isChinese(_ text: String) -> Bool {
        let han = text.unicodeScalars.count { (0x4E00...0x9FFF).contains($0.value) }
        return han * 4 >= text.unicodeScalars.count
    }
}
