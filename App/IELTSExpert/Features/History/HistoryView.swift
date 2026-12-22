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
    @State private var openedEssay: Essay?
    @State private var pendingDeletion: RowID?
    let content: LibraryContent

    var body: some View {
        let rows = rows
        Table(rows, selection: $selection) {
            TableColumn("时间") { Text($0.date.formatted(date: .abbreviated, time: .shortened)).monospacedDigit() }.width(min: 120, ideal: 150)
            TableColumn("内容") { Text($0.title).lineLimit(1) }.width(min: 200, ideal: 320)
            TableColumn("类型") { Text($0.kind).foregroundStyle(.secondary) }.width(min: 70, ideal: 90)
            TableColumn("成绩") { Text($0.result).monospacedDigit() }.width(min: 70, ideal: 90)
            TableColumn("估算分") { Text($0.band).monospacedDigit() }.width(min: 50, ideal: 60)
            TableColumn("用时") { Text($0.elapsed.clock).monospacedDigit() }.width(min: 60, ideal: 70)
        }
        .contextMenu(forSelectionType: RowID.self) { ids in
            if let id = ids.first {
                Button("打开") { open(id) }
                Divider()
                Button("删除…", role: .destructive) { pendingDeletion = id }
            }
        } primaryAction: { ids in
            if let id = ids.first { open(id) }
        }
        .overlay {
            if rows.isEmpty { ContentUnavailableView("还没有记录", systemImage: "clock.arrow.circlepath", description: Text("完成练习或模考后会显示在这里。")) }
        }
        .sheet(item: $openedEssay) { EssaySheet(essay: $0, title: title(of: $0)) }
        .confirmationDialog(
            "删除这条记录？", isPresented: Binding(get: { pendingDeletion != nil }, set: { if !$0 { pendingDeletion = nil } }), presenting: pendingDeletion
        ) { id in
            Button("删除", role: .destructive) { delete(id) }
        } message: { _ in
            Text("删除后无法恢复，错题本不受影响。")
        }
    }

    private var rows: [Row] {
        let attempts = attempts.filter { $0.packID == content.packID }.map { attempt in
            Row(
                id: .attempt(attempt.id), date: attempt.submittedAt ?? attempt.updatedAt,
                title: attempt.isMock ? attempt.unitIDs.compactMap { content.exams[$0]?.title }.joined(separator: " · ") : attempt.title,
                kind: attempt.subject.label + (attempt.isMock ? "模考" : ""),
                result: attempt.submittedAt == nil ? "未交卷" : "\(attempt.correct) / \(attempt.total)",
                band: attempt.band.map { $0.formatted(.number.precision(.fractionLength(1))) } ?? "", elapsed: attempt.elapsed)
        }
        let essays = essays.filter { $0.packID == content.packID }.map { essay in
            Row(
                id: .essay(essay.id), date: essay.submittedAt ?? essay.updatedAt, title: title(of: essay), kind: "写作" + (essay.isMock ? "模考" : ""),
                result: essay.submittedAt == nil ? "草稿" : "\(WordCounter.count(essay.text)) 词", band: "", elapsed: essay.elapsed)
        }
        return (attempts + essays).sorted { $0.date > $1.date }
    }

    private func title(of essay: Essay) -> String {
        content.writing[essay.unitID].map { "Task \($0.task)：\($0.title)" } ?? "写作"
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
