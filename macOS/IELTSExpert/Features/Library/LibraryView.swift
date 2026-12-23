import IELTSPackKit
import SwiftData
import SwiftUI

struct LibraryView: View {
    @Environment(LibraryModel.self) private var library
    @Environment(Navigator.self) private var navigator
    @Query(sort: \Attempt.updatedAt, order: .reverse) private var attempts: [Attempt]
    @Query(sort: \Essay.updatedAt, order: .reverse) private var essays: [Essay]
    @Query private var spellings: [SpellingRecord]
    @State private var filter = LibraryFilter()
    @State private var selection: String?
    @State private var sizing = SidebarTableSizing()
    @State private var sortOrder = [KeyPathComparator(\LibraryRow.part), KeyPathComparator(\LibraryRow.title)]

    let section: SidebarSection
    let content: LibraryContent

    var body: some View {
        let all = rows
        let shown = all.filter(filter.includes).sorted(using: sortOrder)
        table(shown)
            .slidesWithSidebar(sizing)
            .overlay {
                if shown.isEmpty {
                    if filter.isActive {
                        ContentUnavailableView {
                            Label("No Matching Exercises", systemImage: "line.3.horizontal.decrease")
                        } actions: { Button("Clear Filters") { filter.clear() } }
                    } else {
                        ContentUnavailableView.search(text: filter.query)
                    }
                }
            }
            .navigationSubtitle(shown.count == all.count ? "\(all.count) sets" : "\(shown.count) of \(all.count) sets")
            .searchable(text: $filter.query, prompt: "Search titles")
            .toolbar { toolbar(all) }
    }

    private func table(_ rows: [LibraryRow]) -> some View {
        Table(rows, selection: $selection, sortOrder: $sortOrder) {
            TableColumn("Title", value: \.title) { row in
                VStack(alignment: .leading, spacing: 2) {
                    Text(row.title).lineLimit(1)
                    if !row.titleZh.isEmpty { Text(row.titleZh).font(.caption).foregroundStyle(.secondary).lineLimit(1) }
                }
                .padding(.vertical, 3)
                .background { sizing.anchor }
                .accessibilityIdentifier("unit-\(row.id)")
            }
            .width(min: 220, ideal: 340)
            TableColumn(section.partTitle, value: \.part) { Text($0.part == 0 ? "—" : "\($0.part)").monospacedDigit() }
                .width(min: 56, ideal: 56, max: 80)
            TableColumn(section == .writing ? "Category" : "Question Type", value: \.kindsLabel) { Text($0.kindsLabel).foregroundStyle(.secondary).lineLimit(1) }
                .width(min: 80, ideal: 150)
            TableColumn("Average Accuracy", value: \.accuracy) { row in
                Text(row.accuracy < 0 ? "—" : (row.accuracy / 100).formatted(.percent.precision(.fractionLength(0)))).monospacedDigit()
            }
            .width(min: 112, ideal: 112, max: 130)
            TableColumn("Status", value: \.status) { StatusLabel(row: $0) }
                .width(min: 80, ideal: 110)
            if library.isStreaming, section.usesExams {
                TableColumn("Downloaded") { row in
                    if row.isDownloaded { Image(systemName: "checkmark.circle").foregroundStyle(.secondary).accessibilityLabel("Downloaded") }
                }
                .width(50)
            }
        }
        .contextMenu(forSelectionType: String.self) { ids in
            if let id = ids.first {
                Button("Open") { open(id) }
                if section == .listening { Button("Intensive Listening") { navigator.open(.intensive(unitID: id)) } }
                if section == .intensive { Button("Practise") { navigator.open(.exercise(unitID: id)) } }
            }
        } primaryAction: { ids in
            if let id = ids.first { open(id) }
        }
    }

    @ToolbarContentBuilder
    private func toolbar(_ rows: [LibraryRow]) -> some ToolbarContent {
        ToolbarItemGroup {
            if section == .spelling, spellings.contains(where: { $0.packID == content.packID && !$0.isMastered }) {
                Button("Practise Misspelled Words", systemImage: "arrow.counterclockwise") { navigator.open(.spellingMistakes) }
            }
            Menu {
                let albums = content.catalog.albums.filter { $0.subject == section.subject }
                if section.usesExams || section == .writing, albums.count > 1 {
                    Picker("Collection", selection: $filter.album) {
                        Text("All").tag(String?.none)
                        ForEach(albums) { Text($0.title).tag(String?.some($0.id)) }
                    }
                }
                Picker(section.partTitle, selection: $filter.part) {
                    Text("All").tag(Int?.none)
                    ForEach(Set(rows.map(\.part)).sorted(), id: \.self) { Text($0 == 0 ? String(localized: "Unspecified") : "\(section.partTitle) \($0)").tag(Int?.some($0)) }
                }
                Picker(section == .writing ? "Category" : "Question Type", selection: $filter.kind) {
                    Text("All").tag(String?.none)
                    ForEach(Set(rows.flatMap(\.kinds)).sorted(), id: \.self) { Text($0).tag(String?.some($0)) }
                }
                Picker("Status", selection: $filter.status) {
                    Text("All").tag(LibraryRow.Status?.none)
                    ForEach(LibraryRow.Status.allCases, id: \.self) { Text($0.label).tag(LibraryRow.Status?.some($0)) }
                }
                Divider()
                Button("Clear Filters") { filter.clear() }.disabled(!filter.isActive)
            } label: {
                // Without a circle around it, because that makes the lines smaller than the icons next to it.
                Label("Filter", systemImage: "line.3.horizontal.decrease").foregroundStyle(filter.isActive ? AnyShapeStyle(.tint) : AnyShapeStyle(.primary))
            }
            .help("Filter")
            Button("Start", systemImage: "play.fill") { if let selection { open(selection) } }
                .disabled(selection == nil)
                .help("Open the selected exercise")
                .accessibilityIdentifier("open-unit")
        }
    }

    private func open(_ id: String) {
        switch section {
        case .writing: navigator.open(.writing(unitID: id))
        case .intensive: navigator.open(.intensive(unitID: id))
        case .spelling: navigator.open(.spelling(unitID: id))
        case .recall: navigator.open(.recall(unitID: id))
        default: navigator.open(.exercise(unitID: id))
        }
    }

    // MARK: Data

    private var rows: [LibraryRow] {
        switch section {
        case .writing: writingRows
        case .spelling: spellingRows
        case .recall:
            content.catalog.recall.map {
                LibraryRow(id: $0.id, title: $0.title, titleZh: $0.titleZh ?? "", part: $0.part ?? 0, kinds: [$0.subject.label], count: $0.itemCount)
            }
        default: examRows
        }
    }

    private func albums(_ subject: Subject) -> [String: Set<String>] {
        content.catalog.albums.filter { $0.subject == subject }.reduce(into: [:]) { result, album in
            for id in album.unitIDs { result[id, default: []].insert(album.id) }
        }
    }

    private var examRows: [LibraryRow] {
        // Attempts are sorted newest first; only the latest of each unit counts.
        var latest: [String: Attempt] = [:]
        for attempt in attempts where attempt.packID == content.packID && !attempt.isMock {
            for id in attempt.unitIDs where latest[id] == nil { latest[id] = attempt }
        }
        let albums = albums(section.subject)
        return content.catalog.exams.filter { $0.subject == section.subject }.map { exam in
            let attempt = latest[exam.id]
            return LibraryRow(
                id: exam.id, title: exam.title, titleZh: exam.titleZh ?? "", part: exam.part, kinds: exam.kinds.map(\.label), count: exam.questionCount,
                accuracy: exam.averageAccuracy ?? -1, status: attempt.map { $0.submittedAt == nil ? .inProgress : .done } ?? .new,
                result: attempt.flatMap { $0.submittedAt == nil ? nil : "\($0.correct)/\($0.total)" } ?? "",
                isDownloaded: library.downloadedUnits.contains(exam.id), albums: albums[exam.id] ?? [])
        }
    }

    private var writingRows: [LibraryRow] {
        var status: [String: LibraryRow.Status] = [:]
        for essay in essays where essay.packID == content.packID && !essay.isMock {
            if essay.submittedAt == nil { status[essay.unitID] = .inProgress } else if status[essay.unitID] == nil { status[essay.unitID] = .done }
        }
        let albums = albums(.writing)
        return content.catalog.writing.map {
            LibraryRow(
                id: $0.id, title: $0.title, titleZh: $0.titleZh ?? "", part: $0.task, kinds: [$0.category.label], count: 1,
                status: status[$0.id] ?? .new, albums: albums[$0.id] ?? [])
        }
    }

    private var spellingRows: [LibraryRow] {
        let records = Dictionary(grouping: spellings.filter { $0.packID == content.packID }, by: \.unitID)
        return content.catalog.spelling.map { set in
            let mastered = records[set.id]?.count { $0.isMastered } ?? 0
            return LibraryRow(
                id: set.id, title: set.title, titleZh: set.titleZh ?? "", part: set.part ?? 0, kinds: [set.subject.label], count: set.itemCount,
                status: records[set.id] == nil ? .new : mastered >= set.itemCount ? .done : .inProgress,
                result: records[set.id] == nil ? "" : "\(mastered)/\(set.itemCount)")
        }
    }
}

private struct StatusLabel: View {
    let row: LibraryRow

    var body: some View {
        HStack(spacing: 6) {
            switch row.status {
            case .new: Text("—").foregroundStyle(.tertiary)
            case .inProgress: Label(row.status.label, systemImage: "circle.lefthalf.filled").foregroundStyle(.orange)
            case .done: Label(row.status.label, systemImage: "checkmark.circle.fill").foregroundStyle(.green)
            }
            if !row.result.isEmpty { Text(row.result).monospacedDigit().foregroundStyle(.secondary) }
        }
        .lineLimit(1)
    }
}

extension SidebarSection {
    var subject: Subject {
        switch self {
        case .reading: .reading
        case .writing: .writing
        default: .listening
        }
    }

    var partTitle: String {
        switch self {
        case .reading: "Passage"
        case .writing: "Task"
        default: "Part"
        }
    }

    var usesExams: Bool { [.listening, .reading, .intensive].contains(self) }
}
