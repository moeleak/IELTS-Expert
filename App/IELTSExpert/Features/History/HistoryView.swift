import IELTSPackKit
import SwiftData
import SwiftUI

struct HistoryView: View {
    enum RowID: Hashable {
        case attempt(UUID)
        case essay(UUID)
    }

    private struct Row: Identifiable {
        var id: RowID
        var date: Date
        var title: String
        var kind: String
        var result: String
        var band: String
        var elapsed: TimeInterval
    }

    @Environment(Navigator.self) private var navigator
    @Environment(\.modelContext) private var context
    @Query private var attempts: [Attempt]
    @Query private var essays: [Essay]
    @State private var selection: RowID?
    @State private var sizing = SidebarTableSizing()
    @State private var openedEssay: Essay?
    @State private var pendingDeletion: RowID?
    let content: LibraryContent

    var body: some View {
        let rows = rows
        Table(rows, selection: $selection) {
            TableColumn("Date") { Text($0.date.formatted(date: .abbreviated, time: .shortened)).monospacedDigit() }.width(min: 120, ideal: 150)
            TableColumn("Exercise") { Text($0.title).lineLimit(1).background { sizing.anchor } }.width(min: 200, ideal: 320)
            TableColumn("Type") { Text($0.kind).foregroundStyle(.secondary) }.width(min: 70, ideal: 90)
            TableColumn("Score") { Text($0.result).monospacedDigit() }.width(min: 70, ideal: 90)
            TableColumn("Band") { Text($0.band).monospacedDigit() }.width(min: 50, ideal: 60)
            TableColumn("Time") { Text($0.elapsed.clock).monospacedDigit() }.width(min: 60, ideal: 70)
        }
        .contextMenu(forSelectionType: RowID.self) { ids in
            if let id = ids.first {
                Button("Open") { open(id) }
                Divider()
                Button("Delete…", role: .destructive) { pendingDeletion = id }
            }
        } primaryAction: { ids in
            if let id = ids.first { open(id) }
        }
        .slidesWithSidebar(sizing)
        .overlay {
            if rows.isEmpty { ContentUnavailableView("No Records Yet", systemImage: "clock.arrow.circlepath", description: Text("Practices and mock exams appear here once you start them.")) }
        }
        .sheet(item: $openedEssay) { EssaySheet(essay: $0, title: title(of: $0)) }
        .confirmationDialog(
            "Delete this record?", isPresented: Binding(get: { pendingDeletion != nil }, set: { if !$0 { pendingDeletion = nil } }), presenting: pendingDeletion
        ) { id in
            Button("Delete", role: .destructive) { delete(id) }
        } message: { _ in
            Text("This can’t be undone. Your mistakes are not affected.")
        }
    }

    private var rows: [Row] {
        let attempts = attempts.filter { $0.packID == content.packID }.map { attempt in
            Row(
                id: .attempt(attempt.id), date: attempt.submittedAt ?? attempt.updatedAt,
                title: attempt.isMock ? attempt.unitIDs.compactMap { content.exams[$0]?.title }.joined(separator: " · ") : attempt.title,
                kind: attempt.isMock ? attempt.subject.mockTitle : attempt.subject.label,
                result: attempt.submittedAt == nil ? String(localized: "Not submitted") : "\(attempt.correct) / \(attempt.total)",
                band: attempt.band.map { $0.formatted(.number.precision(.fractionLength(1))) } ?? "", elapsed: attempt.elapsed)
        }
        let essays = essays.filter { $0.packID == content.packID }.map { essay in
            Row(
                id: .essay(essay.id), date: essay.submittedAt ?? essay.updatedAt, title: title(of: essay), kind: essay.isMock ? Subject.writing.mockTitle : Subject.writing.label,
                result: essay.submittedAt == nil ? String(localized: "Draft") : String(localized: "\(WordCounter.count(essay.text)) words"), band: "", elapsed: essay.elapsed)
        }
        return (attempts + essays).sorted { $0.date > $1.date }
    }

    private func title(of essay: Essay) -> String {
        content.writing[essay.unitID].map { "Task \($0.task): \($0.title)" } ?? Subject.writing.label
    }

    private func open(_ id: RowID) {
        switch id {
        case .attempt(let id): navigator.open(.attempt(id))
        case .essay(let id):
            guard let essay = essays.first(where: { $0.id == id }) else { return }
            if essay.submittedAt == nil, !essay.isMock { navigator.open(.writing(unitID: essay.unitID)) } else { openedEssay = essay }
        }
    }

    private func delete(_ id: RowID) {
        let store = RecordStore(context: context, packID: content.packID)
        switch id {
        case .attempt(let id): if let attempt = attempts.first(where: { $0.id == id }) { store.delete(attempt) }
        case .essay(let id): if let essay = essays.first(where: { $0.id == id }) { store.delete(essay) }
        }
        selection = nil
    }
}
