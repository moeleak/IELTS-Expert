import IELTSCore
import SwiftUI

struct MistakesView: View {
    @Environment(Navigator.self) private var navigator
    @State private var subject: Subject?
    @State private var showsMastered = false
    @State private var selection: Int64?
    let content: LibraryContent
    let store: RecordStore

    var body: some View {
        let groups = store.mistakeGroups(in: content, subject: subject, includesMastered: showsMastered)
        let mistakes = groups.flatMap(\.mistakes)
        List(selection: $selection) {
            ForEach(groups) { group in
                Section {
                    ForEach(group.mistakes) { row($0).tag($0.id) }
                } header: {
                    HStack {
                        Text(group.unit.title)
                        Text(group.unit.titleZh ?? "").foregroundStyle(.secondary)
                        Spacer()
                        Button("Practise Again") { navigator.open(.practice(unitId: group.unit.id)) }.buttonStyle(.link)
                    }
                }
            }
        }
        .contextMenu(forSelectionType: Int64.self) { ids in
            if let mistake = mistakes.first(where: { ids.contains($0.id) }) {
                Button("Explanations") { open(mistake) }
                Button(mistake.isMastered() ? "Mark as Not Mastered" : "Mark as Mastered") { store.setMastered(mistake, !mistake.isMastered()) }
            }
        } primaryAction: { ids in
            if let mistake = mistakes.first(where: { ids.contains($0.id) }) { open(mistake) }
        }
        .overlay {
            if mistakes.isEmpty { ContentUnavailableView("No Mistakes", systemImage: "checkmark.circle", description: Text("Questions you get wrong are collected here when you submit. Answer one correctly later and it is marked as mastered.")) }
        }
        // Not in the title bar, which changes its buttons in steps of its own when another section is opened.
        .topBar {
            Picker("Subject", selection: $subject) {
                Text("All").tag(Subject?.none)
                Text("Listening").tag(Subject?.some(.listening))
                Text("Reading").tag(Subject?.some(.reading))
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
            .padding(8)
        }
        .navigationSubtitle("\(mistakes.count) questions")
        .toolbar {
            ToolbarItem {
                Toggle("Include Mastered", systemImage: "checkmark.circle", isOn: $showsMastered).help("Include mastered questions")
            }
        }
    }

    private func row(_ mistake: Mistake) -> some View {
        HStack(spacing: 12) {
            Text("Question \(mistake.number)").monospacedDigit().lineLimit(1).frame(width: 80, alignment: .leading)
            Text(mistake.lastResponse.isEmpty ? "Not answered" : "Your answer: \(mistake.lastResponse)").foregroundStyle(.secondary).lineLimit(1)
            Spacer()
            if mistake.isMastered() { Label("Mastered", systemImage: "checkmark").foregroundStyle(.green).font(.caption) }
            if mistake.wrongCount > 1 { Text("Wrong \(mistake.wrongCount) times").font(.caption).foregroundStyle(.orange) }
            Button("Explanations", systemImage: "chevron.right") { open(mistake) }.labelStyle(.iconOnly).buttonStyle(.borderless)
        }
    }

    private func open(_ mistake: Mistake) {
        navigator.open(.mistake(unitId: mistake.unitId, number: mistake.number, response: mistake.lastResponse))
    }
}
