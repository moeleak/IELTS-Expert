import Foundation
import IELTSPackKit
import Observation

nonisolated enum SidebarSection: String, Hashable, CaseIterable {
    case listening, reading, writing
    case intensive, spelling, recall
    case mock
    case history, mistakes

    var label: String {
        switch self {
        case .listening: "听力"
        case .reading: "阅读"
        case .writing: "写作"
        case .intensive: "精听"
        case .spelling: "拼写"
        case .recall: "机经回忆"
        case .mock: "全真模考"
        case .history: "历史"
        case .mistakes: "错题本"
        }
    }

    var symbol: String {
        switch self {
        case .listening: "headphones"
        case .reading: "book"
        case .writing: "pencil.line"
        case .intensive: "waveform"
        case .spelling: "character.cursor.ibeam"
        case .recall: "text.book.closed"
        case .mock: "timer"
        case .history: "clock.arrow.circlepath"
        case .mistakes: "xmark.circle"
        }
    }
}

/// 占满窗口的任务。进行期间侧边栏和更新提示都不显示。
nonisolated enum Activity: Hashable {
    /// 继续未完成的作答，没有则新开一次。
    case practice(unitID: String)
    /// 继续或复盘某次作答。
    case attempt(UUID)
    case mock(Subject, unitIDs: [String])
    case mistake(unitID: String, number: Int, response: String)
    case writing(unitID: String)
    case writingMock(unitIDs: [String])
    case intensive(unitID: String)
    case spelling(unitID: String)
    case spellingMistakes
    case recall(unitID: String)
}

@Observable
final class Navigator {
    var section: SidebarSection? = .listening
    private(set) var activity: Activity?

    func open(_ activity: Activity) { self.activity = activity }
    func close() { activity = nil }
}
