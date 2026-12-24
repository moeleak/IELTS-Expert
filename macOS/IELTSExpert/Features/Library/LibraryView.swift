import IELTSCore
import SwiftUI

struct LibraryView: View {
    @Environment(LibraryModel.self) private var library
    @Environment(Navigator.self) private var navigator
    @State private var filter = LibraryFilter()
    @State private var selection: String?
    @State private var sizing = SidebarTableSizing()
    @State private var sortOrder = [KeyPathComparator(\LibraryRow.part), KeyPathComparator(\LibraryRow.title)]

    let section: SidebarSection
    let content: LibraryContent
    let store: RecordStore

    var body: some View {
        let list = library.rows(of: section, in: content, store: store)
        let shown = list.rows(filter: filter, orders: orders)
        table(shown)
            .slidesWithSidebar(sizing)
            .overlay {
                if shown.isEmpty {
                    if filter.isActive() {
                        ContentUnavailableView {
                            Label("No Matching Exercises", systemImage: "line.3.horizontal.decrease")
                        } actions: { Button("Clear Filters") { filter = filter.cleared() } }
                    } else {
                        ContentUnavailableView.search(text: filter.query)
                    }
                }
            }
            .navigationSubtitle(shown.count == list.rows.count ? "\(shown.count) sets" : "\(shown.count) of \(list.rows.count) sets")
            .searchable(text: $filter.query, prompt: "Search titles")
            .toolbar { toolbar(list) }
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
            TableColumn(section.partTitle(), value: \.part) { Text($0.part == 0 ? "—" : "\($0.part)").monospacedDigit() }
                .width(min: 56, ideal: 56, max: 80)
            TableColumn(section == .writing ? "Category" : "Question Type", value: \.kindsLabel) { Text($0.kindsLabel).foregroundStyle(.secondary).lineLimit(1) }
                .width(min: 80, ideal: 150)
            TableColumn("Average Accuracy", value: \.accuracyOrder) { row in
                Text(row.accuracy.map { ($0 / 100).formatted(.percent.precision(.fractionLength(0))) } ?? "—").monospacedDigit()
            }
            .width(min: 112, ideal: 112, max: 130)
            TableColumn("Status", value: \.statusOrder) { StatusLabel(row: $0) }
                .width(min: 80, ideal: 110)
            if library.isStreaming, section.usesExams() {
                TableColumn("Downloaded") { row in
                    if row.isDownloaded { Image(systemName: "checkmark.circle").foregroundStyle(.secondary).accessibilityLabel("Downloaded") }
                }
                .width(50)
            }
        }
        .contextMenu(forSelectionType: String.self) { ids in
            if let id = ids.first {
                Button("Open") { open(id) }
                if section == .listening { Button("Intensive Listening") { navigator.open(.intensive(unitId: id)) } }
                if section == .intensive { Button("Practise") { navigator.open(.exercise(unitId: id)) } }
            }
        } primaryAction: { ids in
            if let id = ids.first { open(id) }
        }
    }

    @ToolbarContentBuilder
    private func toolbar(_ list: LibraryList) -> some ToolbarContent {
        ToolbarItemGroup {
            if list.hasMisspelledWords {
                Button("Practise Misspelled Words", systemImage: "arrow.counterclockwise") { navigator.open(.spellingMistakes) }
            }
            Menu {
                if !list.choices.albums.isEmpty {
                    Picker("Collection", selection: $filter.album) {
                        Text("All").tag(String?.none)
                        ForEach(list.choices.albums) { Text($0.title).tag(String?.some($0.id)) }
                    }
                }
                Picker(section.partTitle(), selection: $filter.part) {
                    Text("All").tag(Int?.none)
                    ForEach(list.choices.parts) { Text($0.title).tag(Int?.some($0.part)) }
                }
                Picker(section == .writing ? "Category" : "Question Type", selection: $filter.kind) {
                    Text("All").tag(String?.none)
                    ForEach(list.choices.kinds, id: \.self) { Text($0).tag(String?.some($0)) }
                }
                Picker("Status", selection: $filter.status) {
                    Text("All").tag(RowStatus?.none)
                    ForEach(RowStatus.allCases, id: \.self) { Text($0.label()).tag(RowStatus?.some($0)) }
                }
                Divider()
                Button("Clear Filters") { filter = filter.cleared() }.disabled(!filter.isActive())
            } label: {
                // Without a circle around it, because that makes the lines smaller than the icons next to it.
                Label("Filter", systemImage: "line.3.horizontal.decrease").foregroundStyle(filter.isActive() ? AnyShapeStyle(.tint) : AnyShapeStyle(.primary))
            }
            .help("Filter")
            Button("Start", systemImage: "play.fill") { if let selection { open(selection) } }
                .disabled(selection == nil)
                .help("Open the selected exercise")
                .accessibilityIdentifier("open-unit")
        }
    }

    private func open(_ id: String) { navigator.open(section.activity(unitId: id)) }

    /// The table only tells which headers were clicked, the last one first. The library sorts the rows.
    private var orders: [LibraryOrder] {
        let columns: [(PartialKeyPath<LibraryRow>, LibraryColumn)] = [
            (\.title, .title), (\.part, .part), (\.kindsLabel, .kind), (\.accuracyOrder, .accuracy), (\.statusOrder, .status),
        ]
        return sortOrder.compactMap { header in
            columns.first { $0.0 == header.keyPath }.map { LibraryOrder(column: $0.1, isDescending: header.order == .reverse) }
        }
    }
}

/// A header needs values that can be compared.
nonisolated extension LibraryRow {
    fileprivate var accuracyOrder: Double { accuracy ?? -1 }
    fileprivate var statusOrder: Int { RowStatus.allCases.firstIndex(of: status) ?? 0 }
}

private struct StatusLabel: View {
    let row: LibraryRow

    var body: some View {
        HStack(spacing: 6) {
            switch row.status {
            case .new: Text("—").foregroundStyle(.tertiary)
            case .inProgress: Label(row.status.label(), systemImage: "circle.lefthalf.filled").foregroundStyle(.orange)
            case .done: Label(row.status.label(), systemImage: "checkmark.circle.fill").foregroundStyle(.green)
            }
            if !row.result.isEmpty { Text(row.result).monospacedDigit().foregroundStyle(.secondary) }
        }
        .lineLimit(1)
    }
}
