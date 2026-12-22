import IELTSPackKit
import SwiftUI

/// 拖动选项时携带题组，避免放进别的题组。
struct OptionPayload {
    let groupID: String
    let label: String

    var encoded: String { "\(groupID)|\(label)" }

    init(groupID: String, label: String) {
        self.groupID = groupID
        self.label = label
    }

    init?(_ text: String) {
        let parts = text.split(separator: "|", maxSplits: 1)
        guard parts.count == 2 else { return nil }
        groupID = String(parts[0])
        label = String(parts[1])
    }
}

/// 配对题的空位：可点开菜单选择，也可把选项拖进来。
struct OptionSlot: View {
    @Environment(ExamSession.self) private var session
    @State private var isTargeted = false
    let number: Int
    let group: QuestionGroup
    let matching: QuestionGroup.Matching

    var body: some View {
        if session.isReview { AnswerBadge(number: number) } else { slot }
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
                Button("清除", role: .destructive) { session.respond(number, nil) }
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
        .frame(minWidth: 90, maxWidth: 260)
        .fixedSize(horizontal: true, vertical: false)
        .overlay { if session.current == number || isTargeted { RoundedRectangle(cornerRadius: 6).strokeBorder(.tint, lineWidth: 1.5) } }
        .dropDestination(for: String.self) { items, _ in
            guard let payload = items.first.flatMap(OptionPayload.init), payload.groupID == group.id else { return false }
            session.place(payload.label, at: number, in: group, reusable: matching.reusable)
            return true
        } isTargeted: { isTargeted = $0 }
        .accessibilityLabel("第 \(number) 题")
        .accessibilityIdentifier("slot-\(number)")
    }
}

extension Option {
    /// 选项文字与标签相同时只显示一次。
    var menuTitle: String { text.isEmpty || text == label ? label : "\(label)  \(text)" }
}

/// 可拖动的选项列表。不可重复使用时，已用过的选项变淡。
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
            }
            if matching.reusable { Text("选项可以重复使用").font(.caption).foregroundStyle(.secondary) }
        }
    }
}
