import Foundation

// What views need from the types of the library besides their fields.

nonisolated extension Album: Identifiable {}
nonisolated extension AppUpdate: Identifiable { public var id: String { version } }
nonisolated extension Essay: Identifiable {}
nonisolated extension ExamSummary: Identifiable {}
nonisolated extension ExamUnit: Identifiable {}
nonisolated extension FilterAlbum: Identifiable {}
nonisolated extension FilterPart: Identifiable { public var id: Int { part } }
nonisolated extension HistoryRow: Identifiable {}
nonisolated extension LibraryRow: Identifiable {}
nonisolated extension Mistake: Identifiable {}
nonisolated extension MistakeGroup: Identifiable { public var id: String { unit.id } }
nonisolated extension NoteItem: Identifiable { public var id: Int64 { annotation.id } }
nonisolated extension PaperChoice: Identifiable {}
nonisolated extension Question: Identifiable {}
nonisolated extension QuestionGroup: Identifiable {}
nonisolated extension QuestionMarker: Identifiable {}
nonisolated extension SpellingItem: Identifiable {}
nonisolated extension TranscriptSentence: Identifiable { public var id: Int { index } }

nonisolated extension ExamUnit {
    /// Of all groups, in their order.
    public var questions: [Question] { groups.flatMap(\.questions) }
}

nonisolated extension Transcript {
    /// Of all speakers, in their order.
    public var sentences: [TranscriptSentence] { segments.flatMap(\.sentences) }
}

nonisolated extension TextSpan {
    public init(_ range: NSRange) { self.init(start: range.location, length: range.length) }
    public var range: NSRange { NSRange(location: start, length: length) }
}
