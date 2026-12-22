import Foundation
import IELTSPackKit

/// 题库列表中的一行，各模块共用。
nonisolated struct LibraryRow: Identifiable, Hashable {
    enum Status: Int, Comparable, CaseIterable {
        case new, inProgress, done
        static func < (a: Self, b: Self) -> Bool { a.rawValue < b.rawValue }

        var label: String {
            switch self {
            case .new: "未做"
            case .inProgress: "进行中"
            case .done: "已完成"
            }
        }
    }

    var id: String
    var title: String
    var titleZh: String
    var part: Int
    var kinds: [String]
    var count: Int
    /// 平均正确率，没有数据时为 -1，排序时垫底。
    var accuracy: Double = -1
    var status: Status = .new
    /// 最近一次成绩，例如 “8/10”。
    var result: String = ""
    var isDownloaded = false
    var albums: Set<String> = []

    var kindsLabel: String { kinds.joined(separator: "、") }

    func matches(_ query: String) -> Bool {
        query.isEmpty || title.localizedStandardContains(query) || titleZh.localizedStandardContains(query)
    }
}

/// 列表的筛选条件。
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
