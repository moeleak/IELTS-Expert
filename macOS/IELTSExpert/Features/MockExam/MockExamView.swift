import IELTSPackKit
import SwiftData
import SwiftUI

struct MockExamView: View {
    @Environment(Navigator.self) private var navigator
    @Query private var attempts: [Attempt]
    @Query private var essays: [Essay]
    @State private var papers: [Subject: [String]] = [:]
    let content: LibraryContent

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
        .onAppear { for subject in Subject.allCases where papers[subject] == nil { draw(subject) } }
    }

    private func card(_ subject: Subject, _ summary: LocalizedStringKey) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label(subject.label, systemImage: subject.symbol).font(.title3.bold())
                Spacer()
                Button("Shuffle", systemImage: "shuffle") { draw(subject) }
                Button("Start") { start(subject) }
                    .buttonStyle(.borderedProminent)
                    .disabled(papers[subject] == nil)
                    .accessibilityIdentifier("start-\(subject.rawValue)")
            }
            Text(summary).foregroundStyle(.secondary)
            if let paper = papers[subject] {
                ForEach(Array(paper.enumerated()), id: \.offset) { index, id in
                    let part = index + 1
                    HStack {
                        Text("\(subject == .writing ? "Task" : subject.partName) \(part)").foregroundStyle(.secondary).frame(width: 80, alignment: .leading)
                        UnitPicker(choices: choices(subject, part: part), selection: Binding(get: { id }, set: { papers[subject]?[index] = $0 }))
                    }
                }
            } else {
                Text("This question pack is missing some parts needed for a full paper.").foregroundStyle(.secondary)
            }
        }
        .padding(18)
        .floatingSurface()
    }

    private func choices(_ subject: Subject, part: Int) -> [UnitPicker.Choice] {
        subject == .writing
            ? content.catalog.writing.filter { $0.task == part }.map { .init(id: $0.id, title: $0.title, titleZh: $0.titleZh ?? "") }
            : content.catalog.exams.filter { $0.subject == subject && $0.part == part }.map { .init(id: $0.id, title: $0.title, titleZh: $0.titleZh ?? "") }
    }

    private func draw(_ subject: Subject) {
        var generator = SystemRandomNumberGenerator()
        if subject == .writing {
            papers[subject] = MockPaper.random(
                writing: content.catalog.writing, attempted: Set(essays.filter { $0.packID == content.packID }.map(\.unitID)), using: &generator)
        } else {
            papers[subject] = MockPaper.random(
                subject, exams: content.catalog.exams, attempted: Set(attempts.filter { $0.packID == content.packID }.flatMap(\.unitIDs)), using: &generator)
        }
    }

    private func start(_ subject: Subject) {
        guard let paper = papers[subject] else { return }
        papers[subject] = nil
        navigator.open(subject == .writing ? .writingMock(unitIDs: paper) : .mock(subject, unitIDs: paper))
    }
}

/// A button for choosing a unit, with search.
private struct UnitPicker: View {
    struct Choice: Identifiable {
        var id: String
        var title: String
        var titleZh: String
    }

    let choices: [Choice]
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
                List(choices.filter { query.isEmpty || $0.title.localizedStandardContains(query) || $0.titleZh.localizedStandardContains(query) }) { choice in
                    Button {
                        selection = choice.id
                        isPresented = false
                    } label: {
                        HStack {
                            VStack(alignment: .leading) {
                                Text(choice.title)
                                Text(choice.titleZh).font(.caption).foregroundStyle(.secondary)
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
