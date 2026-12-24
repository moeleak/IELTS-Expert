import IELTSCore
import SwiftUI

struct MockExamView: View {
    @Environment(Navigator.self) private var navigator
    @State private var papers: [Subject: [String]] = [:]
    let practice: Practice

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                card(.listening, "4 parts, 40 questions. The recording is played once only, followed by 2 minutes to check your answers.")
                card(.reading, "3 passages, 40 questions, 60 minutes.")
                card(.writing, "Task 1 and Task 2, 60 minutes. Not graded automatically.")
            }
            .padding(24)
            .frame(maxWidth: 760)
            .frame(maxWidth: .infinity)
        }
        .onAppear { for subject in Subject.allCases where papers[subject] == nil { papers[subject] = practice.drawPaper(subject) } }
        // Without a button in it, the title bar would be lower than that of the other sections, and their buttons would appear late when they are opened from here.
        .navigationSubtitle("Listening, Reading and Writing")
        .toolbar {
            ToolbarItem {
                Button("Shuffle All", systemImage: "shuffle") { for subject in Subject.allCases { papers[subject] = practice.drawPaper(subject) } }
                    .help("Choose other parts for all three papers")
                    .accessibilityIdentifier("shuffle-all")
            }
        }
    }

    private func card(_ subject: Subject, _ summary: LocalizedStringKey) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label(subject.label(), systemImage: subject.symbol).font(.title3.bold())
                Spacer()
                Button("Shuffle", systemImage: "shuffle") { papers[subject] = practice.drawPaper(subject) }
                Button("Start") { start(subject) }
                    .buttonStyle(.borderedProminent)
                    .disabled(papers[subject] == nil)
                    .accessibilityIdentifier("start-\(subject)")
            }
            Text(summary).foregroundStyle(.secondary)
            if let paper = papers[subject] {
                ForEach(Array(paper.enumerated()), id: \.offset) { index, id in
                    let part = index + 1
                    HStack {
                        Text("\(subject.partName()) \(part)").foregroundStyle(.secondary).frame(width: 80, alignment: .leading)
                        UnitPicker(choices: practice.paperChoices(subject, part: part), selection: Binding(get: { id }, set: { papers[subject]?[index] = $0 }))
                    }
                }
            } else {
                Text("This question pack is missing some parts needed for a full paper.").foregroundStyle(.secondary)
            }
        }
        .padding(18)
        .floatingSurface()
    }

    private func start(_ subject: Subject) {
        guard let paper = papers[subject] else { return }
        papers[subject] = nil
        navigator.open(subject == .writing ? .writingMock(unitIds: paper) : .mock(subject: subject, unitIds: paper))
    }
}

/// A button for choosing a unit, with search.
private struct UnitPicker: View {
    let choices: [PaperChoice]
    @Binding var selection: String
    @State private var isPresented = false
    @State private var query = ""

    var body: some View {
        let chosen = choices.first { $0.id == selection }
        Button { isPresented = true } label: {
            HStack {
                Text(chosen?.title ?? String(localized: "Choose")).lineLimit(1)
                Text(chosen?.titleZh ?? "").foregroundStyle(.secondary).lineLimit(1)
                Spacer()
                Image(systemName: "chevron.up.chevron.down").imageScale(.small).foregroundStyle(.secondary)
            }
        }
        .popover(isPresented: $isPresented, arrowEdge: .bottom) {
            VStack(spacing: 0) {
                TextField("Search", text: $query).textFieldStyle(.roundedBorder).padding(10)
                List(choices.filter { searchMatches(text: $0.title, query: query) || searchMatches(text: $0.titleZh ?? "", query: query) }) { choice in
                    Button {
                        selection = choice.id
                        isPresented = false
                    } label: {
                        HStack {
                            VStack(alignment: .leading) {
                                Text(choice.title)
                                Text(choice.titleZh ?? "").font(.caption).foregroundStyle(.secondary)
                            }
                            Spacer()
                            if choice.id == selection { Image(systemName: "checkmark").foregroundStyle(.tint) }
                        }
                        .contentShape(.rect)
                    }
                    .buttonStyle(.plain)
                }
            }
            .frame(width: 380, height: 420)
        }
    }
}
