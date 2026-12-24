import IELTSCore
import SwiftUI

struct HistoryView: View {
    @Environment(Navigator.self) private var navigator
    @State private var selection: UUID?
    @State private var sizing = SidebarTableSizing()
    @State private var openedEssay: HistoryRow?
    @State private var pendingDeletion: HistoryRow?
    let content: LibraryContent
    let store: RecordStore

    var body: some View {
        let rows = store.history(in: content)
        Table(rows, selection: $selection) {
            TableColumn("Date") { Text($0.date.formatted(date: .abbreviated, time: .shortened)).monospacedDigit() }.width(min: 120, ideal: 150)
            TableColumn("Exercise") { Text($0.title).lineLimit(1).background { sizing.anchor } }.width(min: 200, ideal: 320)
            TableColumn("Type") { Text($0.kind).foregroundStyle(.secondary) }.width(min: 70, ideal: 90)
            TableColumn("Score") { Text($0.result).monospacedDigit() }.width(min: 70, ideal: 90)
            TableColumn("Band") { Text($0.band).monospacedDigit() }.width(min: 50, ideal: 60)
            TableColumn("Time") { Text($0.elapsed.clock).monospacedDigit() }.width(min: 60, ideal: 70)
        }
        .contextMenu(forSelectionType: UUID.self) { ids in
            if let row = rows.first(where: { ids.contains($0.id) }) {
                Button("Open") { open(row) }
                Divider()
                Button("Delete…", role: .destructive) { pendingDeletion = row }
            }
        } primaryAction: { ids in
            if let row = rows.first(where: { ids.contains($0.id) }) { open(row) }
        }
        .slidesWithSidebar(sizing)
        .overlay {
            if rows.isEmpty { ContentUnavailableView("No Records Yet", systemImage: "clock.arrow.circlepath", description: Text("Practices and mock exams appear here once you start them.")) }
        }
        .sheet(item: $openedEssay) { row in if let essay = store.essay(row.id) { EssaySheet(essay: essay, title: row.title) } }
        .confirmationDialog(
            "Delete this record?", isPresented: Binding(get: { pendingDeletion != nil }, set: { if !$0 { pendingDeletion = nil } }), presenting: pendingDeletion
        ) { row in
            Button("Delete", role: .destructive) { delete(row) }
        } message: { _ in
            Text("This can’t be undone. Your mistakes are not affected.")
        }
        // Without a button in it, the title bar would be lower than that of the other sections, and their buttons would appear late when they are opened from here.
        .navigationSubtitle("\(rows.count) records")
        .toolbar {
            ToolbarItem {
                Button("Open", systemImage: "arrow.forward") { if let row = rows.first(where: { $0.id == selection }) { open(row) } }
                    .disabled(!rows.contains { $0.id == selection })
                    .help("Open the selected record")
                    .accessibilityIdentifier("open-record")
            }
        }
    }

    private func open(_ row: HistoryRow) {
        if let activity = row.activity { navigator.open(activity) } else { openedEssay = row }
    }

    private func delete(_ row: HistoryRow) {
        if row.isEssay { store.deleteEssay(row.id) } else { store.deleteAttempt(row.id) }
        selection = nil
    }
}
