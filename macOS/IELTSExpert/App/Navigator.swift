import IELTSPackKit
import SwiftUI

nonisolated enum SidebarSection: String, Hashable, CaseIterable {
    case listening, reading, writing
    case intensive, spelling, recall
    case mock
    case history, mistakes

    var label: String {
        switch self {
        case .listening: String(localized: "Listening")
        case .reading: String(localized: "Reading")
        case .writing: String(localized: "Writing")
        case .intensive: String(localized: "Intensive Listening")
        case .spelling: String(localized: "Spelling")
        case .recall: String(localized: "Recall")
        case .mock: String(localized: "Mock Exam")
        case .history: String(localized: "History")
        case .mistakes: String(localized: "Mistakes")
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

/// A task that fills the window. The sidebar and update notices are hidden while it runs.
nonisolated enum Activity: Hashable {
    /// Continues an unfinished attempt. Without one, reviews the last submitted attempt, or starts the first one.
    case exercise(unitID: String)
    /// Continues an unfinished attempt, or starts a new one.
    case practice(unitID: String)
    /// Continues or reviews a particular attempt.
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
    /// Kept here, because the main view is created again after each exercise.
    var columns = NavigationSplitViewVisibility.all
    private(set) var activity: Activity?

    func open(_ activity: Activity) { self.activity = activity }
    func close() { activity = nil }
}
