import IELTSPackKit
import SwiftData
import SwiftUI

/// The notes panel on the right: lists every note in the passage and questions, to edit or delete in place.
struct NotesPanel: View {
    struct Source {
        let unitID: String
        let part: Int
        /// Version 1.0 didn't store the quoted text, so it is taken from the passage.
        var passage: Passage?
    }

    @Environment(\.examTheme) private var theme
    @Environment(\.modelContext) private var context
    @Environment(ExamNotes.self) private var notes
    @FocusState private var focused: PersistentIdentifier?
    @Query private var annotations: [Annotation]
    private let sources: [Source]
    private let packID: String

    init(sources: [Source], packID: String) {
        self.sources = sources
        self.packID = packID
        let ids = sources.map(\.unitID)
        _annotations = Query(filter: #Predicate<Annotation> { $0.packID == packID && $0.note != nil && ids.contains($0.unitID) }, sort: \.createdAt)
    }

    private var store: RecordStore { RecordStore(context: context, packID: packID) }

    var body: some View {
        if let theme {
            VStack(spacing: 0) {
                HStack {
                    Text("Notes").font(.custom("Arial", fixedSize: 17))
                    Spacer()
                    Button { notes.isPresented = false } label: { Image(systemName: "xmark").font(.system(size: 14, weight: .black)).frame(width: 32, height: 32).contentShape(.rect) }
                        .buttonStyle(.plain)
                        .accessibilityLabel("Close notes")
                }
                .padding(.horizontal, 16)
                .frame(height: 56)
                .overlay(alignment: .bottom) { theme[\.hairline].frame(height: 1) }
                ScrollView {
                    VStack(spacing: 2) { ForEach(annotations) { row($0, theme: theme) } }
                }
                .overlay { if annotations.isEmpty { Text("Select any text, then choose Note.").foregroundStyle(theme[\.faint]).multilineTextAlignment(.center).padding(24) } }
                .background(theme[\.submit])
            }
            .frame(width: 300)
            .overlay(alignment: .leading) { theme[\.hairline].frame(width: 1) }
            .task(id: notes.focused) { focused = notes.focused }
            .onChange(of: focused) { store.save() }
            .onDisappear { store.save() }
        }
    }

    private func row(_ annotation: Annotation, theme: ExamTheme) -> some View {
        let isFocused = focused == annotation.persistentModelID
        return VStack(alignment: .leading, spacing: 12) {
            quote(annotation).lineLimit(3)
            TextField("Start typing your note", text: Binding(get: { annotation.note ?? "" }, set: { annotation.note = $0 }), axis: .vertical)
                .textFieldStyle(.plain)
                .foregroundStyle(theme[\.text])
                .focused($focused, equals: annotation.persistentModelID)
                .padding(8)
                .background(theme[\.background])
                .border(theme[\.accent])
                .accessibilityIdentifier("note-field")
            Button { store.delete(annotation) } label: { Text(verbatim: "Delete") }.buttonStyle(.plain).frame(maxWidth: .infinity, alignment: .trailing)
        }
        .padding(16)
        .foregroundStyle(isFocused ? theme[\.annotatedText] : theme[\.text])
        .background(isFocused ? theme[\.note] : theme[\.background])
    }

    private func quote(_ annotation: Annotation) -> Text {
        guard let source = sources.first(where: { $0.unitID == annotation.unitID }) else { return Text("") }
        var excerpt = annotation.quote ?? ""
        if annotation.quote == nil, let paragraphs = source.passage?.paragraphs, paragraphs.indices.contains(annotation.paragraph) {
            excerpt = TextContent(ParagraphContent(paragraphs[annotation.paragraph]).text).quote(annotation.range)
        }
        return Text("\(Text("Part \(source.part)").bold())  \(Text(excerpt).italic())")
    }
}
