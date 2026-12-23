import IELTSPackKit
import SwiftData
import SwiftUI

struct MainView: View {
    @Environment(Navigator.self) private var navigator
    @Query(filter: #Predicate<Mistake> { $0.masteredAt == nil }) private var openMistakes: [Mistake]
    let content: LibraryContent

    var body: some View {
        @Bindable var navigator = navigator
        NavigationSplitView(columnVisibility: $navigator.columns) {
            List(selection: $navigator.section) {
                Section("Practice") { rows([.listening, .reading, .writing]) }
                Section("Training") { rows([.intensive, .spelling, .recall]) }
                Section("Exam") { rows([.mock]) }
                Section("Records") { rows([.history, .mistakes]) }
            }
            .safeAreaInset(edge: .bottom) { SidebarStatus() }
            .toolbar(removing: .sidebarToggle)
            // Has to come last, because removing the button drops the widths that were set before it.
            .navigationSplitViewColumnWidth(min: 190, ideal: 210, max: 280)
        } detail: {
            detail.navigationTitle((navigator.section ?? .listening).label)
        }
        .background { SidebarButton(columns: $navigator.columns) }
    }

    private func rows(_ sections: [SidebarSection]) -> some View {
        ForEach(sections, id: \.self) { section in
            Label(section.label, systemImage: section.symbol)
                .badge(section == .mistakes ? openMistakes.count { $0.packID == content.packID } : 0)
                .tag(section)
                .accessibilityIdentifier("sidebar-\(section.rawValue)")
        }
    }

    @ViewBuilder
    private var detail: some View {
        switch navigator.section ?? .listening {
        case .mock: MockExamView(content: content)
        case .history: HistoryView(content: content)
        case .mistakes: MistakesView(content: content)
        case let section: LibraryView(section: section, content: content).id(section)
        }
    }
}
