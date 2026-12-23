import IELTSPackKit
import SwiftData
import SwiftUI

/// The notes panel on the right: lists every note in the passage and questions, to edit or delete in place.
struct NotesPanel: View {
    struct Source {
        let unitID: String
        let part: Int
        /// Nil for writing tasks.
        var unit: ExamUnit?
    }

    private struct Note: Identifiable {
        let annotation: Annotation
        var id: ObjectIdentifier { ObjectIdentifier(annotation) }
    }

    static let width: CGFloat = 300

    @Environment(\.examTheme) private var theme
    @Environment(\.modelContext) private var context
    @Environment(ExamNotes.self) private var notes
    @Query private var annotations: [Annotation]
    private let sources: [Source]
    private let packID: String

    init(sources: [Source], packID: String) {
        self.sources = sources
        self.packID = packID
        let ids = sources.map(\.unitID)
        _annotations = Query(filter: #Predicate<Annotation> { $0.packID == packID && $0.note != nil && ids.contains($0.unitID) }, sort: \.createdAt)
    }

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
                .background { theme[\.background].shadow(color: theme[\.text].opacity(0.4), radius: 4, y: 2) }
                .zIndex(1)
                ScrollViewReader { proxy in
                    ScrollView {
                        VStack(spacing: 3) {
                            // Identified by the object, so that a row and its focus survive when SwiftData replaces the identifier of a new note.
                            ForEach(sorted.map(Note.init)) { note in
                                let annotation = note.annotation
                                NoteRow(annotation: annotation, title: title(annotation), store: RecordStore(context: context, packID: packID)) { proxy.scrollTo(note.id) }
                            }
                        }
                        .padding(.top, 3)
                        .padding(.leading, 3)
                    }
                }
                .overlay { if annotations.isEmpty { Text("Select any text, then choose Note.").foregroundStyle(theme[\.faint]).multilineTextAlignment(.center).padding(24) } }
                .background(theme[\.sidebar])
            }
            .frame(width: Self.width)
            .overlay(alignment: .leading) { theme[\.hairline].frame(width: 1) }
            // Deleting the last note closes the panel. It can still be opened without notes.
            .onChange(of: annotations.isEmpty) { if annotations.isEmpty { notes.isPresented = false } }
        }
    }

    /// In the order of the text, not of writing, as in the exam.
    private var sorted: [Annotation] {
        sources.flatMap { source in
            let order = ReadingOrder(source.unit)
            return annotations.filter { $0.unitID == source.unitID }.sorted { order.precedes(($0.key, $0.location), ($1.key, $1.location)) }
        }
    }

    private func title(_ annotation: Annotation) -> Text {
        guard let source = sources.first(where: { $0.unitID == annotation.unitID }) else { return Text("") }
        var excerpt = annotation.quote ?? ""
        // Version 1.0 didn't store the quoted text, so take it from the passage.
        if annotation.quote == nil, let paragraphs = source.unit?.passage?.paragraphs, paragraphs.indices.contains(annotation.paragraph) {
            excerpt = TextContent(ParagraphContent(paragraphs[annotation.paragraph]).text).quote(annotation.range)
        }
        return Text("\(Text("Part \(source.part)").bold())  \(Text(excerpt).italic())")
    }
}

/// Each row keeps track of its own focus. A focus shared by the whole panel can't move to a new note, because its row doesn't exist yet when the note is requested.
private struct NoteRow: View {
    @Environment(\.examTheme) private var theme
    @Environment(ExamNotes.self) private var notes
    @FocusState private var isFocused: Bool
    @Bindable var annotation: Annotation
    let title: Text
    let store: RecordStore
    let scrollToRow: () -> Void

    var body: some View {
        if let theme {
            let isRequested = notes.requested === annotation
            VStack(alignment: .leading, spacing: 16) {
                title.lineLimit(3)
                TextField("Start typing your note", text: Binding(get: { annotation.note ?? "" }, set: { annotation.note = $0 }), axis: .vertical)
                    .textFieldStyle(.plain)
                    .foregroundStyle(theme[isFocused && theme.contrast != .blackOnWhite ? \.annotatedText : \.text])
                    .focused($isFocused)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 3)
                    .frame(minHeight: 46, alignment: .topLeading)
                    .background(theme[isFocused && theme.contrast != .blackOnWhite ? \.note : \.background], in: .rect(cornerRadius: 3))
                    .overlay { RoundedRectangle(cornerRadius: 3).strokeBorder(theme[isFocused ? \.noteFieldFocused : \.noteField], lineWidth: isFocused ? 2 : 1) }
                    .contentShape(.rect)
                    .onTapGesture { isFocused = true }
                    .accessibilityIdentifier("note-field")
                Button { store.delete(annotation) } label: { Text(verbatim: "Delete") }
                    .buttonStyle(.plain)
                    .foregroundStyle(theme[isFocused ? \.annotatedText : \.link])
                    .frame(maxWidth: .infinity, alignment: .trailing)
            }
            .padding(.horizontal, 15)
            .padding(.vertical, 20)
            .foregroundStyle(theme[isFocused ? \.annotatedText : \.text])
            .background(theme[isFocused ? \.note : \.background], in: .rect(cornerRadius: 3))
            .task(id: isRequested) {
                guard isRequested else { return }
                isFocused = true
                scrollToRow()
                notes.requested = nil
            }
            .onChange(of: isFocused) { store.save() }
            .onDisappear { store.save() }
        }
    }
}
