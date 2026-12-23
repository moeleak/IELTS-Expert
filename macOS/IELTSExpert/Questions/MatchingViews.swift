import IELTSPackKit
import SwiftUI

/// The gap of a matching question: choose from its menu or drag an option in.
struct OptionSlot: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    let number: Int
    let group: QuestionGroup
    let matching: QuestionGroup.Matching

    var body: some View {
        if session.isReview {
            AnswerBadge(number: number)
        } else {
            Group {
                if theme != nil { ExamSlot(number: number, group: group, matching: matching) } else { slot }
            }
            .overlay {
                SlotBorder(number: number, group: group, matching: matching).allowsHitTesting(false)
            }
        }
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
        .frame(maxWidth: 260, alignment: .leading)
        .fixedSize(horizontal: true, vertical: false)
        .accessibilityLabel("Question \(number)")
        .accessibilityIdentifier("slot-\(number)")
    }
}

/// Only the outline needs to change as a drag passes over a gap.
private struct SlotBorder: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    @State private var isTargeted = false
    let number: Int
    let group: QuestionGroup
    let matching: QuestionGroup.Matching

    var body: some View {
        let isCurrent = session.current == number || isTargeted
        if let theme {
            let isEmpty = session.responses[number] == nil
            RoundedRectangle(cornerRadius: 5).strokeBorder(
                isCurrent ? theme[\.accent] : isEmpty ? theme[\.navigation] : theme[\.chip],
                style: StrokeStyle(lineWidth: isCurrent ? 2 : 1, dash: isEmpty ? [4, 2.5] : []))
        } else if isCurrent {
            RoundedRectangle(cornerRadius: 6).strokeBorder(.tint, lineWidth: 1.5)
        }
        OptionDropTarget(groupID: group.id, isTargeted: $isTargeted) { payload in
            _ = session.place(payload, at: number, in: group, reusable: matching.reusable)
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
                .draggableOption(OptionPayload(groupID: group.id, label: option.label))
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("chip-\(group.questions[0].number)-\(option.label)")
            }
            if matching.reusable { Text("Options can be used more than once").font(.caption).foregroundStyle(.secondary) }
        }
    }
}
