import Foundation

// What views need from the types of the library besides their fields.

extension Album: Identifiable {}
extension AppUpdate: Identifiable { public var id: String { version } }
extension Essay: Identifiable {}
extension ExamSummary: Identifiable {}
extension ExamUnit: Identifiable {}
extension FilterAlbum: Identifiable {}
extension FilterPart: Identifiable { public var id: Int { part } }
extension HistoryRow: Identifiable {}
extension LibraryRow: Identifiable {}
extension Mistake: Identifiable {}
extension MistakeGroup: Identifiable { public var id: String { unit.id } }
extension NoteItem: Identifiable { public var id: Int64 { annotation.id } }
extension PaperChoice: Identifiable {}
extension Question: Identifiable {}
extension QuestionGroup: Identifiable {}
extension QuestionMarker: Identifiable {}
extension SpellingItem: Identifiable {}
extension TranscriptSentence: Identifiable { public var id: Int { index } }

extension TextSpan {
    public init(_ range: NSRange) { self.init(start: range.location, length: range.length) }
    public var range: NSRange { NSRange(location: start, length: length) }
}
