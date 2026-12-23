import AppKit
import SwiftUI

/// A popover shown next to the selected text in the native appearance.
///
/// Two things used to misplace it: the content size was only known after showing it, and `NSTextView` has flipped coordinates, which makes it easy to swap the top and bottom edges.
/// So measure the content first, and mark the line of text with an unflipped anchor view.
final class AnnotationPopover: NSPopover, NSPopoverDelegate {
    private final class Anchor: NSView {
        override func hitTest(_ point: NSPoint) -> NSView? { nil }
    }

    private let anchor = Anchor()
    /// Stays alive until the closing animation has finished and the anchor is removed.
    private var whileShown: AnnotationPopover?

    /// `rect` is in the coordinates of `view`. The popover appears below it, or above it when there is not enough room.
    func show(_ content: some View, below rect: NSRect, in view: NSView) {
        behavior = .transient
        animates = !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        delegate = self
        replace(with: content)
        anchor.frame = rect
        view.addSubview(anchor)
        whileShown = self
        show(relativeTo: anchor.bounds, of: anchor, preferredEdge: .minY)
    }

    /// Changes the content in place. A popover on screen animates to the new size and keeps pointing at the same text.
    func replace(with content: some View) {
        let controller = NSHostingController(rootView: content)
        controller.sizingOptions = []
        let size = controller.sizeThatFits(in: CGSize(width: 420, height: 420))
        // Start at the old size, because setting the controller resizes the popover without an animation.
        if isShown { controller.view.setFrameSize(contentSize) }
        contentViewController = controller
        contentSize = size
    }

    func popoverDidClose(_ notification: Notification) {
        anchor.removeFromSuperview()
        whileShown = nil
    }
}

/// One of the actions shown after selecting text or clicking an existing highlight.
struct AnnotationAction: Identifiable {
    enum Kind: String {
        case note, highlight, delete

        var symbol: String {
            switch self {
            case .note: "square.and.pencil"
            case .highlight: "highlighter"
            case .delete: "trash"
            }
        }
    }

    let kind: Kind
    let title: String
    let perform: () -> Void

    var id: String { "annotate-\(kind.rawValue)" }
}

/// The actions in the native appearance; the exam style uses `ExamPopover`.
struct AnnotationMenu: View {
    let actions: [AnnotationAction]

    var body: some View {
        HStack(spacing: 2) {
            ForEach(actions) { action in
                Button(action: action.perform) {
                    Label(action.title, systemImage: action.kind.symbol).padding(.horizontal, 10).frame(height: 28).contentShape(.rect)
                }
                .buttonStyle(AnnotationButtonStyle())
                .accessibilityIdentifier(action.id)
            }
        }
        .padding(5)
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
