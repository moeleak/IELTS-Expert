import IELTSPackKit
import SwiftData
import SwiftUI

struct MistakesView: View {
    @Environment(Navigator.self) private var navigator
    @Query(sort: \Mistake.lastWrongAt, order: .reverse) private var mistakes: [Mistake]
    @State private var subject: Subject?
    @State private var showsMastered = false
    @State private var selection: PersistentIdentifier?
    let content: LibraryContent

    var body: some View {
        let shown = mistakes.filter { mistake in
            mistake.packID == content.packID && content.exams[mistake.unitID] != nil && (showsMastered || mistake.masteredAt == nil)
                && (subject.map { $0.rawValue == mistake.subjectRaw } ?? true)
        }
        // Groups mistakes by unit, the most recent first.
        let order = shown.reduce(into: [String]()) { if !$0.contains($1.unitID) { $0.append($1.unitID) } }
        let groups = Dictionary(grouping: shown, by: \.unitID)
        List(selection: $selection) {
            ForEach(order, id: \.self) { unitID in
                Section {
                    ForEach((groups[unitID] ?? []).sorted { $0.number < $1.number }) { row($0).tag($0.persistentModelID) }
                } header: {
                    HStack {
                        Text(content.exams[unitID]?.title ?? "")
                        Text(content.exams[unitID]?.titleZh ?? "").foregroundStyle(.secondary)
                        Spacer()
                        Button("重做这套") { navigator.open(.practice(unitID: unitID)) }.buttonStyle(.link)
                    }
                }
            }
        }
        .contextMenu(forSelectionType: PersistentIdentifier.self) { ids in
            if let mistake = mistakes.first(where: { ids.contains($0.persistentModelID) }) {
                Button("查看解析") { open(mistake) }
                Button(mistake.masteredAt == nil ? "标为已掌握" : "移回错题") { mistake.masteredAt = mistake.masteredAt == nil ? .now : nil }
            }
        } primaryAction: { ids in
            if let mistake = mistakes.first(where: { ids.contains($0.persistentModelID) }) { open(mistake) }
        }
        .overlay {
            if shown.isEmpty { ContentUnavailableView("没有错题", systemImage: "checkmark.circle", description: Text("交卷后答错的题会自动收集到这里，之后答对会标为已掌握。")) }
        }
        .navigationSubtitle("\(shown.count) 题")
        .toolbar {
            ToolbarItemGroup {
                Picker("科目", selection: $subject) {
                    Text("全部").tag(Subject?.none)
                    Text("听力").tag(Subject?.some(.listening))
                    Text("阅读").tag(Subject?.some(.reading))
                }
                .pickerStyle(.segmented)
                Toggle("包含已掌握", systemImage: "checkmark.circle", isOn: $showsMastered).help("包含已掌握的题")
            }
        }
    }

    private func row(_ mistake: Mistake) -> some View {
        HStack(spacing: 12) {
            Text("第 \(mistake.number) 题").monospacedDigit().frame(width: 64, alignment: .leading)
            Text(mistake.lastResponse.isEmpty ? "未作答" : "你的答案：\(mistake.lastResponse)").foregroundStyle(.secondary).lineLimit(1)
            Spacer()
            if mistake.masteredAt != nil { Label("已掌握", systemImage: "checkmark").foregroundStyle(.green).font(.caption) }
            if mistake.wrongCount > 1 { Text("错 \(mistake.wrongCount) 次").font(.caption).foregroundStyle(.orange) }
            Button("查看解析", systemImage: "chevron.right") { open(mistake) }.labelStyle(.iconOnly).buttonStyle(.borderless)
        }
    }

    private func open(_ mistake: Mistake) {
        navigator.open(.mistake(unitID: mistake.unitID, number: mistake.number, response: mistake.lastResponse))
    }
}
