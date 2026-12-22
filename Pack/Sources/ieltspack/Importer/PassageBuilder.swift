import Foundation
import IELTSPackKit

/// 正文以带句子索引的 segments 为准，再从 article 补回标题、导语和脚注。
enum PassageBuilder {
    /// `positions[i]` 是第 i 个原始段落在结果中的下标。
    static func build(segments: [RawArticle.Segment], article: String?, fallbackTitle: String) -> (passage: Passage, positions: [Int]) {
        let raw = segments.map { segment in
            Passage.Paragraph(sentences: segment.sentences.map { .init(index: $0.index, text: collapse($0.text)) })
        }
        let (body, bodyIndex) = labelled(raw)

        var title = fallbackTitle
        var notes: [Int: [String]] = [:] // 插在第几个正文段落之前
        if let article {
            // 同一段在两份数据里的切分可能不同，因此与全文比较，而不是逐段比较。
            var owners: [[String]: Set<Int>] = [:]
            for (i, segment) in segments.enumerated() {
                for shingle in shingles(words(segment.sentences.map(\.text).joined(separator: " "))) { owners[shingle, default: []].insert(i) }
            }
            var next = 0
            let labels = Set(body.compactMap(\.label))
            for (order, text) in paragraphs(article).enumerated() {
                let words = words(text)
                if order == 0, words.count <= 20 {
                    title = text
                    continue
                }
                let wanted = shingles(words)
                let found = wanted.compactMap { owners[$0] }
                // 个别字词可能不同，六成以上三词片段相同即认为正文已包含这一段。
                if !wanted.isEmpty, Double(found.count) >= Double(wanted.count) * 0.6 {
                    // 短句可能碰巧出现在后文，不能用来确定位置。
                    guard words.count >= 15 else { continue }
                    var hits: [Int: Int] = [:]
                    for i in found.joined() { hits[i, default: 0] += 1 }
                    if let last = hits.filter({ $0.value * 5 >= found.count }).keys.max() { next = bodyIndex[last] + 1 }
                } else if let label = parseLabel(text)?.label, labels.contains(label) {
                    // 带段落字母的是正文的另一种措辞；句子索引只对应 segments，故以后者为准。
                    if let index = body.firstIndex(where: { $0.label == label }) { next = index + 1 }
                } else {
                    notes[next, default: []].append(text)
                }
            }
        }

        var paragraphs: [Passage.Paragraph] = []
        var starts: [Int] = []
        for index in 0...body.count {
            paragraphs += (notes[index] ?? []).map { .init(role: .note, sentences: [.init(index: nil, text: $0)]) }
            if index < body.count {
                starts.append(paragraphs.count)
                paragraphs.append(body[index])
            }
        }
        return (Passage(title: title, paragraphs: paragraphs), bodyIndex.map { starts[$0] })
    }

    /// 段首的 “A ” 只有在 A、B、C… 连续出现时才是段落字母，否则可能是冠词。
    /// 单独成段的 “Section A” 并入下一段。`indexes[i]` 是第 i 个输入段落的新下标。
    static func labelled(_ paragraphs: [Passage.Paragraph]) -> (paragraphs: [Passage.Paragraph], indexes: [Int]) {
        var found: [Int: String] = [:]
        for index in paragraphs.indices {
            guard let label = paragraphs[index].sentences.first.flatMap({ parseLabel($0.text) })?.label else { continue }
            if label == String(Character(Unicode.Scalar(UInt8(65 + found.count)))) {
                found[index] = label
            } else if label == "A", found.count == 1 {
                found = [index: label]
            }
        }
        guard found.count >= 3 else { return (paragraphs, Array(paragraphs.indices)) }

        var result: [Passage.Paragraph] = []
        var indexes: [Int] = []
        var pending: String?
        for index in paragraphs.indices {
            var paragraph = paragraphs[index]
            indexes.append(result.count)
            if let label = found[index], let parsed = parseLabel(paragraph.sentences[0].text) {
                paragraph.label = label
                if parsed.rest.isEmpty { paragraph.sentences.removeFirst() } else { paragraph.sentences[0].text = parsed.rest }
                if paragraph.sentences.isEmpty, index + 1 < paragraphs.count, found[index + 1] == nil {
                    pending = label
                    continue
                }
            } else if let label = pending {
                paragraph.label = label
            }
            pending = nil
            result.append(paragraph)
        }
        return (result, indexes)
    }

    /// 识别 “A …”、“A.”、“(A) …” 和单独的 “Section A”。
    static func parseLabel(_ text: String) -> (label: String, rest: String)? {
        if let match = text.wholeMatch(of: /Section\s+([A-Z])\.?/) { return (String(match.output.1), "") }
        guard let match = text.firstMatch(of: /^(?:\(([A-Z])\)|([A-Z]))\.?(?:\s+|$)/), let label = match.output.1 ?? match.output.2 else { return nil }
        return (String(label), String(text[match.range.upperBound...]))
    }

    private static func paragraphs(_ article: String) -> [String] {
        var converter = HTMLConverter()
        return converter.blocks(from: article).compactMap {
            guard case .text(let block) = $0 else { return nil }
            let text = collapse(block.inlines.plainText)
            return text.isEmpty ? nil : text
        }
    }

    private static func words(_ text: String) -> [String] {
        text.lowercased().split { !$0.isLetter && !$0.isNumber }.map(String.init)
    }

    private static func shingles(_ words: [String]) -> Set<[String]> {
        words.count < 3 ? Set([words].filter { !$0.isEmpty }) : Set((0...(words.count - 3)).map { Array(words[$0..<($0 + 3)]) })
    }

    static func collapse(_ text: String) -> String {
        text.replacingOccurrences(of: "\u{200B}", with: "").split(whereSeparator: \.isWhitespace).joined(separator: " ")
    }
}
