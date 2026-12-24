import IELTSCore
import SwiftUI

/// The notes panel on the right: lists every note in the passage and questions, to edit or delete in place.
struct NotesPanel: View {
    static let width: CGFloat = 300

    @Environment(\.examTheme) private var theme
    let notes: ExamNotes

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
                            ForEach(notes.items) { item in NoteRow(notes: notes, item: item) { proxy.scrollTo(item.id) } }
                        }
                        .padding(.top, 3)
                        .padding(.leading, 3)
                    }
                }
                .overlay { if notes.items.isEmpty { Text("Select any text, then choose Note.").foregroundStyle(theme[\.faint]).multilineTextAlignment(.center).padding(24) } }
                .background(theme[\.sidebar])
            }
            .frame(width: Self.width)
            .overlay(alignment: .leading) { theme[\.hairline].frame(width: 1) }
        }
    }
}

/// Each row keeps track of its own focus. A focus shared by the whole panel can't move to a new note, because its row doesn't exist yet when the note is requested.
private struct NoteRow: View {
    @Environment(\.examTheme) private var theme
    @FocusState private var isFocused: Bool
    let notes: ExamNotes
    let item: NoteItem
    let scrollToRow: () -> Void

    /// Read the note from the panel, not from the last update of this view: the field asks for it again while someone types.
    private var text: Binding<String> {
        Binding { notes.items.first { $0.id == item.id }?.annotation.note ?? "" } set: { notes.write($0, to: item.id) }
    }

    var body: some View {
        if let theme {
            let isRequested = notes.requested == item.id
            VStack(alignment: .leading, spacing: 16) {
                Text("\(Text("Part \(item.part)").bold())  \(Text(item.annotation.quote).italic())").lineLimit(3)
                TextField("Start typing your note", text: text, axis: .vertical)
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
                Button { notes.delete(item.id) } label: { Text(verbatim: "Delete") }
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
                notes.focused()
            }
        }
    }
}
