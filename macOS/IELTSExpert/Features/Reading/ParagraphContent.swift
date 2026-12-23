import Foundation
import IELTSPackKit

/// The whole text of a paragraph and the position of each sentence in it.
nonisolated struct ParagraphContent: Equatable {
    let text: String
    private let sentences: [(index: Int, range: NSRange)]

    init(_ paragraph: Passage.Paragraph) {
        var text = ""
        var sentences: [(Int, NSRange)] = []
        for sentence in paragraph.sentences {
            if !text.isEmpty { text += " " }
            let start = text.utf16.count
            text += sentence.text
            if let index = sentence.index { sentences.append((index, NSRange(location: start, length: text.utf16.count - start))) }
        }
        self.text = text
        self.sentences = sentences
    }

    /// The range covering the given sentences, or nil if there is none.
    func range(of indices: ClosedRange<Int>) -> NSRange? {
        let matching = sentences.filter { indices.contains($0.index) }.map(\.range)
        guard let first = matching.first else { return nil }
        return matching.dropFirst().reduce(first) { NSUnionRange($0, $1) }
    }

    static func == (a: Self, b: Self) -> Bool { a.text == b.text && a.sentences.elementsEqual(b.sentences, by: ==) }
}
