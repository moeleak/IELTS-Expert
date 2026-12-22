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
                        Button("Practise Again") { navigator.open(.practice(unitID: unitID)) }.buttonStyle(.link)
                    }
                }
            }
        }
        .contextMenu(forSelectionType: PersistentIdentifier.self) { ids in
            if let mistake = mistakes.first(where: { ids.contains($0.persistentModelID) }) {
                Button("Explanations") { open(mistake) }
                Button(mistake.masteredAt == nil ? "Mark as Mastered" : "Mark as Not Mastered") { mistake.masteredAt = mistake.masteredAt == nil ? .now : nil }
            }
        } primaryAction: { ids in
            if let mistake = mistakes.first(where: { ids.contains($0.persistentModelID) }) { open(mistake) }
        }
        .overlay {
            if shown.isEmpty { ContentUnavailableView("No Mistakes", systemImage: "checkmark.circle", description: Text("Questions you get wrong are collected here when you submit. Answer one correctly later and it is marked as mastered.")) }
        }
        .navigationSubtitle("\(shown.count) questions")
        .toolbar {
            ToolbarItemGroup {
                Picker("Subject", selection: $subject) {
                    Text("All").tag(Subject?.none)
                    Text("Listening").tag(Subject?.some(.listening))
                    Text("Reading").tag(Subject?.some(.reading))
                }
                .pickerStyle(.segmented)
                Toggle("Include Mastered", systemImage: "checkmark.circle", isOn: $showsMastered).help("Include mastered questions")
            }
        }
    }

    private func row(_ mistake: Mistake) -> some View {
        HStack(spacing: 12) {
            Text("Question \(mistake.number)").monospacedDigit().frame(width: 64, alignment: .leading)
            Text(mistake.lastResponse.isEmpty ? "Not answered" : "Your answer: \(mistake.lastResponse)").foregroundStyle(.secondary).lineLimit(1)
            Spacer()
            if mistake.masteredAt != nil { Label("Mastered", systemImage: "checkmark").foregroundStyle(.green).font(.caption) }
            if mistake.wrongCount > 1 { Text("Wrong \(mistake.wrongCount) times").font(.caption).foregroundStyle(.orange) }
            Button("Explanations", systemImage: "chevron.right") { open(mistake) }.labelStyle(.iconOnly).buttonStyle(.borderless)
        }
    }

    private func open(_ mistake: Mistake) {
        navigator.open(.mistake(unitID: mistake.unitID, number: mistake.number, response: mistake.lastResponse))
    }
}
