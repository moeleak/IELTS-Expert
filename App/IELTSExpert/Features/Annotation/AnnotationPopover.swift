import AppKit
import SwiftUI

/// A popover shown next to the selected text.
///
/// Two things used to misplace it: the content size was only known after showing it, and `NSTextView` has flipped coordinates, which makes it easy to swap the top and bottom edges.
/// So measure the content first, and mark the line of text with an unflipped anchor view.
final class AnnotationPopover: NSPopover, NSPopoverDelegate {
    private final class Anchor: NSView {
        override func hitTest(_ point: NSPoint) -> NSView? { nil }
    }

    private let anchor = Anchor()

    /// `rect` is in the coordinates of `view`. The popover appears below it, or above it when there is not enough room.
    func show(_ content: some View, below rect: NSRect, in view: NSView, appearance: NSAppearance?) {
        let controller = NSHostingController(rootView: content)
        controller.sizingOptions = []
        contentViewController = controller
        contentSize = controller.sizeThatFits(in: CGSize(width: 420, height: 420))
        behavior = .transient
        animates = false
        self.appearance = appearance
        delegate = self
        anchor.frame = rect
        view.addSubview(anchor)
        show(relativeTo: anchor.bounds, of: anchor, preferredEdge: .minY)
    }

    func popoverDidClose(_ notification: Notification) { anchor.removeFromSuperview() }
}

/// The actions shown after selecting text or clicking an existing highlight.
struct AnnotationMenu: View {
    struct Item: Identifiable {
        let id: String
        let title: String
        let symbol: String
        let action: () -> Void
    }

    let items: [Item]
    let theme: ExamTheme?

    var body: some View {
        HStack(spacing: theme == nil ? 2 : 6) {
            ForEach(items) { item in
                Button(action: item.action) {
                    if let theme {
                        VStack(spacing: 4) {
                            Image(systemName: item.symbol).font(.system(size: 16, weight: .medium))
                            Text(item.title).font(.custom("Arial", fixedSize: 12)).multilineTextAlignment(.center)
                        }
                        .foregroundStyle(theme[\.control])
                        .frame(minWidth: 52, minHeight: 44)
                        .contentShape(.rect)
                    } else {
                        Label(item.title, systemImage: item.symbol).padding(.horizontal, 10).frame(height: 28).contentShape(.rect)
                    }
                }
                .buttonStyle(AnnotationButtonStyle())
                .accessibilityIdentifier(item.id)
            }
        }
        .padding(theme == nil ? 5 : 6)
        .fixedSize()
    }
}

private struct AnnotationButtonStyle: ButtonStyle {
    @State private var isHovering = false

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .background(isHovering || configuration.isPressed ? AnyShapeStyle(.quaternary) : AnyShapeStyle(.clear), in: .rect(cornerRadius: 7))
            .onHover { isHovering = $0 }
    }
}

/// The panel for writing a note in the native appearance.
struct NoteEditor: View {
    @State private var text: String
    @FocusState private var isFocused: Bool
    let onSave: (String?) -> Void
    let onDelete: (() -> Void)?

    init(note: String, onSave: @escaping (String?) -> Void, onDelete: (() -> Void)?) {
        _text = State(initialValue: note)
        self.onSave = onSave
        self.onDelete = onDelete
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Note").font(.headline)
            TextEditor(text: $text)
                .font(.body)
                .scrollContentBackground(.hidden)
                .padding(6)
                .background(.quaternary.opacity(0.5), in: .rect(cornerRadius: 8))
                .focused($isFocused)
                .accessibilityIdentifier("note-field")
            HStack {
                if let onDelete { Button("Delete", role: .destructive, action: onDelete) }
                Spacer()
                Button("Save") {
                    let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
                    onSave(trimmed.isEmpty ? nil : trimmed)
                }
                .buttonStyle(.borderedProminent)
                .keyboardShortcut(.return, modifiers: .command)
            }
        }
        .padding(14)
        .frame(width: 300, height: 190)
        .onAppear { isFocused = true }
    }
}
