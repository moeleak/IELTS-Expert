import Foundation

/// The result of a dictation: aligns the input with the sentence word by word.
public enum Dictation {
    public enum State: Hashable, Sendable { case correct, missed, extra }

    public struct Word: Hashable, Sendable {
        public var text: String
        public var state: State
    }

    public static func compare(_ input: String, with reference: String) -> [Word] {
        let expected = words(in: reference)
        let typed = words(in: input)
        let difference = typed.map(key).difference(from: expected.map(key))
        var missed: Set<Int> = []
        var extra: Set<Int> = []
        for change in difference {
            switch change {
            case .remove(let offset, _, _): missed.insert(offset)
            case .insert(let offset, _, _): extra.insert(offset)
            }
        }
        var result: [Word] = []
        var (i, j) = (0, 0)
        while i < expected.count || j < typed.count {
            if i < expected.count, missed.contains(i) {
                result.append(Word(text: expected[i], state: .missed))
                i += 1
            } else if j < typed.count, extra.contains(j) {
                result.append(Word(text: typed[j], state: .extra))
                j += 1
            } else {
                result.append(Word(text: expected[i], state: .correct))
                i += 1
                j += 1
            }
        }
        return result
    }

    private static func words(in text: String) -> [String] {
        text.split(whereSeparator: \.isWhitespace).map(String.init).filter { !key($0).isEmpty }
    }

    /// Ignores case, punctuation and curly quotes.
    private static func key(_ word: String) -> String {
        word.lowercased().filter { $0.isLetter || $0.isNumber }
    }
}
