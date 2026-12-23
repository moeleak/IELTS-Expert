import Foundation
import IELTSPackKit

/// Where annotated text appears, from the top of the passage to the last question. The exam lists notes in this order.
nonisolated struct ReadingOrder {
    private var ranks: [String: Int] = [:]

    init(_ unit: ExamUnit? = nil) {
        guard let unit else { return }
        var anchors = unit.passage.map { ["title"] + $0.paragraphs.indices.map { Annotation.key(paragraph: $0) } } ?? []
        for group in unit.groups {
            anchors += ["instructions", "title", "content", "stem"].map { "\(group.id)/\($0)" }
            for question in group.questions { anchors += ["\(question.id)/prompt", "\(question.id)/option"] }
            anchors.append("\(group.id)/option")
        }
        ranks = Dictionary(zip(anchors, 0...), uniquingKeysWith: min)
    }

    func precedes(_ first: (anchor: String, location: Int), _ second: (anchor: String, location: Int)) -> Bool {
        let ranks = (rank(of: first.anchor), rank(of: second.anchor))
        if ranks.0 != ranks.1 { return ranks.0 < ranks.1 }
        // Positions inside tables and lists are numbers, so 10 comes after 9.
        return switch first.anchor.compare(second.anchor, options: .numeric) {
        case .orderedAscending: true
        case .orderedDescending: false
        case .orderedSame: first.location < second.location
        }
    }

    /// An anchor such as "group/content/2/1.0" belongs to the longest known beginning.
    private func rank(of anchor: String) -> Int {
        var prefix = anchor[...]
        while true {
            if let rank = ranks[String(prefix)] { return rank }
            guard let slash = prefix.lastIndex(of: "/") else { return .max }
            prefix = prefix[..<slash]
        }
    }
}
