import AppKit
import IELTSPackKit
import SwiftUI

/// The gap of a matching question: choose from its menu or drag an option in.
struct OptionSlot: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    @State private var isTargeted = false
    let number: Int
    let group: QuestionGroup
    let matching: QuestionGroup.Matching

    var body: some View {
        if session.isReview { AnswerBadge(number: number) } else if theme != nil { ExamSlot(number: number, group: group, matching: matching) } else { slot }
    }

    private var slot: some View {
        let chosen = session.responses[number]
        return Menu {
            ForEach(matching.options, id: \.label) { option in
                Button { session.place(option.label, at: number, in: group, reusable: matching.reusable) } label: {
                    Text(option.menuTitle)
                    if option.label == chosen { Image(systemName: "checkmark") }
                }
            }
            if chosen != nil {
                Divider()
                Button("Clear", role: .destructive) { session.respond(number, nil) }
            }
        } label: {
            if let chosen, let option = matching.options.first(where: { $0.label == chosen }) {
                Text(option.menuTitle).lineLimit(1).truncationMode(.tail)
            } else {
                Text("\(number)").foregroundStyle(.secondary)
            }
        }
        .menuStyle(.button)
        .buttonStyle(.bordered)
        .tint(isTargeted ? .accentColor : nil)
        .frame(maxWidth: 260, alignment: .leading)
        .fixedSize(horizontal: true, vertical: false)
        .overlay {
            if session.current == number || isTargeted { RoundedRectangle(cornerRadius: 6).strokeBorder(.tint, lineWidth: 1.5) }
            OptionDropTarget(isTargeted: $isTargeted) { payload in
                session.place(payload, at: number, in: group, reusable: matching.reusable)
            }
        }
        .accessibilityLabel("Question \(number)")
        .accessibilityIdentifier("slot-\(number)")
    }
}

/// SwiftUI's drop animation leaves the dragged row over the newly filled menu.
/// AppKit can remove the preview as soon as the option lands.
private struct OptionDropTarget: NSViewRepresentable {
    @Binding var isTargeted: Bool
    let place: (OptionPayload) -> Bool

    func makeNSView(context: Context) -> Target {
        let view = Target()
        view.registerForDraggedTypes([.string])
        return view
    }

    func updateNSView(_ view: Target, context: Context) {
        view.target = self
    }

    final class Target: NSView {
        var target: OptionDropTarget?

        // Leave ordinary clicks to the menu underneath.
        override func hitTest(_ point: NSPoint) -> NSView? { nil }

        override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
            guard sender.draggingSource != nil else { return [] }
            target?.isTargeted = true
            return .copy
        }

        override func draggingExited(_ sender: NSDraggingInfo?) {
            target?.isTargeted = false
        }

        override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool {
            sender.animatesToDestination = false
            return true
        }

        override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
            target?.isTargeted = false
            guard let text = sender.draggingPasteboard.string(forType: .string), let payload = OptionPayload(text) else { return false }
            return target?.place(payload) == true
        }
    }
}

extension Option {
    /// Shown once when the text of an option equals its label.
    var menuTitle: String { text.isEmpty || text == label ? label : "\(label)  \(text)" }
}

/// The list of draggable options. Options that can be used only once fade after use.
struct OptionBank: View {
    @Environment(ExamSession.self) private var session
    let group: QuestionGroup
    let matching: QuestionGroup.Matching

    var body: some View {
        let used = matching.reusable ? [] : session.chosenLabels(in: group)
        VStack(alignment: .leading, spacing: 6) {
            if let title = group.subtitle { Text(title).font(.headline) }
            ForEach(matching.options, id: \.label) { option in
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text(option.label).bold().frame(minWidth: 24, alignment: .leading)
                    Text(option.text)
                    Spacer(minLength: 0)
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background(.quaternary.opacity(0.4), in: .rect(cornerRadius: 8))
                .opacity(used.contains(option.label) ? 0.4 : 1)
                .contentShape(.rect)
                .draggable(OptionPayload(groupID: group.id, label: option.label).encoded)
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("chip-\(group.questions[0].number)-\(option.label)")
            }
            if matching.reusable { Text("Options can be used more than once").font(.caption).foregroundStyle(.secondary) }
        }
    }
}
