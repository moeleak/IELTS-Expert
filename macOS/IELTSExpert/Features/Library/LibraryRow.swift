import Foundation
import IELTSPackKit

/// A row of the library, shared by all sections.
nonisolated struct LibraryRow: Identifiable, Hashable {
    enum Status: Int, Comparable, CaseIterable {
        case new, inProgress, done
        static func < (a: Self, b: Self) -> Bool { a.rawValue < b.rawValue }

        var label: String {
            switch self {
            case .new: String(localized: "Not Started")
            case .inProgress: String(localized: "In Progress")
            case .done: String(localized: "Completed")
            }
        }
    }

    var id: String
    var title: String
    var titleZh: String
    var part: Int
    var kinds: [String]
    var count: Int
    /// Average accuracy, or -1 without data so that it sorts last.
    var accuracy: Double = -1
    var status: Status = .new
    /// The latest score, such as "8/10".
    var result: String = ""
    var isDownloaded = false
    var albums: Set<String> = []

    var kindsLabel: String { kinds.formatted(.list(type: .and, width: .narrow)) }

    func matches(_ query: String) -> Bool {
        query.isEmpty || title.localizedStandardContains(query) || titleZh.localizedStandardContains(query)
    }
}

/// Filters of the list.
nonisolated struct LibraryFilter: Equatable {
    var query = ""
    var album: String?
    var part: Int?
    var kind: String?
    var status: LibraryRow.Status?

    var isActive: Bool { album != nil || part != nil || kind != nil || status != nil }

    func includes(_ row: LibraryRow) -> Bool {
        (album.map(row.albums.contains) ?? true) && (part.map { $0 == row.part } ?? true) && (kind.map(row.kinds.contains) ?? true)
            && (status.map { $0 == row.status } ?? true) && row.matches(query)
    }

    mutating func clear() { self = LibraryFilter(query: query) }
}
