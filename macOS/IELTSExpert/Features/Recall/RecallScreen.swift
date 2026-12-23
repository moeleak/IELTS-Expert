import IELTSPackKit
import SwiftUI

struct RecallScreen: View {
    /// Hides one language to recall it from the other.
    enum Cover: String, CaseIterable {
        case none, english, chinese

        var label: String {
            switch self {
            case .none: String(localized: "English and Chinese")
            case .english: String(localized: "Hide English")
            case .chinese: String(localized: "Hide Chinese")
            }
        }
    }

    @Environment(Navigator.self) private var navigator
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    @State private var cover: Cover = .none
    @State private var revealed: Set<String> = []
    let document: RecallDocument

    var body: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 24) {
                ForEach(Array(document.sections.enumerated()), id: \.offset) { index, section in
                    VStack(alignment: .leading, spacing: 10) {
                        if let title = section.title { Text(title).font(.system(size: textSize + 4, weight: .bold)) }
                        ForEach(Array(section.entries.enumerated()), id: \.offset) { row, entry in self.entry(entry, id: "\(index)-\(row)") }
                    }
                }
            }
            .padding(24)
            .frame(maxWidth: 820)
            .frame(maxWidth: .infinity)
        }
        .background(.background)
        .font(.system(size: textSize))
        .navigationTitle(document.title)
        .navigationSubtitle(document.titleZh ?? String(localized: "Recall"))
        .onChange(of: cover) { revealed = [] }
        .toolbar {
            ToolbarItem(placement: .navigation) {
                Button("Back", systemImage: "chevron.left") { navigator.close() }.accessibilityIdentifier("close-activity")
            }
            ToolbarItemGroup {
                Picker("Show", selection: $cover) { ForEach(Cover.allCases, id: \.self) { Text($0.label).tag($0) } }
                    .pickerStyle(.segmented)
                TextSizeButton()
            }
        }
    }

    private func entry(_ entry: RecallDocument.Entry, id: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            if let english = entry.english { line(english, isCovered: cover == .english, id: id) }
            if let chinese = entry.chinese { line(chinese, isCovered: cover == .chinese, id: id).foregroundStyle(.secondary) }
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(.quaternary.opacity(0.3), in: .rect(cornerRadius: 10))
    }

    @ViewBuilder
    private func line(_ text: String, isCovered: Bool, id: String) -> some View {
        if isCovered, !revealed.contains(id) {
            Button { revealed.insert(id) } label: {
                Text(text).hidden().overlay { RoundedRectangle(cornerRadius: 5).fill(.quaternary).overlay { Text("Click to reveal").font(.caption).foregroundStyle(.secondary) } }
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Hidden. Click to reveal.")
        } else {
            Text(text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
        }
    }
}
