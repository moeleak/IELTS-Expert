import IELTSCore
import SwiftUI

struct MainView: View {
    @Environment(Navigator.self) private var navigator
    let practice: Practice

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
            detail.navigationTitle((navigator.section ?? .listening).label())
        }
        .background { SidebarButton(columns: $navigator.columns) }
    }

    private func rows(_ sections: [SidebarSection]) -> some View {
        ForEach(sections, id: \.self) { section in
            Label(section.label(), systemImage: section.symbol)
                .badge(section == .mistakes ? practice.store.openMistakeCount : 0)
                .tag(section)
                .accessibilityIdentifier(section.identifier())
        }
    }

    @ViewBuilder
    private var detail: some View {
        switch navigator.section ?? .listening {
        // Another question pack has other papers.
        case .mock: MockExamView(practice: practice).id(ObjectIdentifier(practice))
        case .history: HistoryView(content: practice.content, store: practice.store)
        case .mistakes: MistakesView(content: practice.content, store: practice.store)
        case let section: LibraryView(section: section, content: practice.content, store: practice.store).id(section)
        }
    }
}
