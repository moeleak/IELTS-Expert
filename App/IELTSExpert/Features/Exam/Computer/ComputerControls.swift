import IELTSPackKit
import SwiftUI

/// 题号。当前题带蓝框。
struct ExamNumber: View {
    @Environment(\.examTheme) private var theme
    @Environment(ExamSession.self) private var session
    let marker: QuestionMarker

    var body: some View {
        if let theme {
            let isCurrent = session.current.map(marker.numbers.contains) ?? false
            Text(marker.label)
                .font(theme.font(weight: .bold))
                .padding(.horizontal, 4)
                .padding(.vertical, 3)
                .frame(minWidth: 29 * theme.scale)
                .overlay { RoundedRectangle(cornerRadius: 3).strokeBorder(isCurrent ? theme[\.accent] : .clear, lineWidth: 2) }
                .accessibilityLabel("第 \(marker.label) 题")
        }
    }
}

/// 单选或多选的一行。选中后整行变色。
struct ExamChoiceRow: View {
    @Environment(\.examTheme) private var theme
    @State private var isHovering = false
    /// 只有题目要求按字母作答时才显示。
    let letter: String?
    let text: String
    let isSelected: Bool
    let isMultiple: Bool
    let isEnabled: Bool
    let identifier: String
    /// 选项文字的批注位置。
    let anchor: String
    let action: () -> Void

    var body: some View {
        if let theme {
            Button(action: action) {
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    ExamMark(isSelected: isSelected, isMultiple: isMultiple)
                    if let letter, letter != text { Text(letter) }
                    AnnotatedText(text, anchor: anchor, onClick: isEnabled ? action : nil).frame(maxWidth: .infinity, alignment: .leading)
                }
                .padding(.vertical, 11)
                .padding(.leading, 13)
                .padding(.trailing, 10)
                .background(isSelected ? theme[\.selected] : isHovering && isEnabled ? theme[\.hover] : .clear)
                .contentShape(.rect)
            }
            .buttonStyle(.plain)
            .disabled(!isEnabled)
            .onHover { isHovering = $0 }
            .accessibilityLabel(letter == nil || letter == text ? text : "\(letter ?? "")  \(text)")
            .accessibilityAddTraits(isSelected ? .isSelected : [])
            .accessibilityIdentifier(identifier)
        }
    }
}

/// 单选圆点或多选方框。
struct ExamMark: View {
    @Environment(\.examTheme) private var theme
    let isSelected: Bool
    let isMultiple: Bool

    var body: some View {
        let symbol = isMultiple ? (isSelected ? "checkmark.square.fill" : "square") : (isSelected ? "largecircle.fill.circle" : "circle")
        Image(systemName: symbol)
            .font(.system(size: (theme?.points ?? 16) * 0.85))
            .foregroundStyle(isSelected ? theme?[\.mark] ?? .accentColor : theme?[\.faint] ?? .secondary)
    }
}

/// 填空框。没有内容时居中显示粗体题号。
struct ExamBlank: View {
    @Environment(\.examTheme) private var theme
    @Environment(ExamSession.self) private var session
    @FocusState private var isFocused: Bool
    let number: Int

    var body: some View {
        if let theme {
            let response = session.responses[number] ?? ""
            TextField("", text: Binding(get: { response }, set: { session.respond(number, $0) }))
                .textFieldStyle(.plain)
                .font(theme.font())
                .autocorrectionDisabled()
                .focused($isFocused)
                .padding(.horizontal, 8)
                .frame(width: 140 * theme.scale, height: 24 * theme.scale)
                .background(theme[\.background], in: .rect(cornerRadius: 3))
                .overlay { if response.isEmpty { Text("\(number)").font(theme.font(weight: .bold)).allowsHitTesting(false).accessibilityHidden(true) } }
                .overlay {
                    RoundedRectangle(cornerRadius: 3)
                        .strokeBorder(session.current == number ? theme[\.accent] : theme[\.control], lineWidth: session.current == number ? 2 : 1)
                }
                .onSubmit { session.move(by: 1) }
                .onChange(of: isFocused) { if isFocused { session.current = number } }
                .onChange(of: session.focusRequest) { _, request in if request.number == number { isFocused = true } }
                .accessibilityLabel("第 \(number) 题")
                .accessibilityIdentifier("blank-\(number)")
        }
    }
}

/// 配对题的虚线空位。可以把选项拖进来，也可以先点选项再点空位。
struct ExamSlot: View {
    @Environment(\.examTheme) private var theme
    @Environment(ExamSession.self) private var session
    @State private var isTargeted = false
    let number: Int
    let group: QuestionGroup
    let matching: QuestionGroup.Matching

    private var option: Option? { session.responses[number].flatMap { chosen in matching.options.first { $0.label == chosen } } }

    var body: some View {
        if let theme {
            let option = option
            let isCurrent = session.current == number || isTargeted
            Group {
                if let option {
                    Text(option.examTitle(showsLetter: group.showsOptionLetters))
                        .font(theme.font(weight: matching.headings ? .bold : .regular))
                        .multilineTextAlignment(.leading)
                        .fixedSize(horizontal: false, vertical: true)
                } else {
                    Text("\(number)").font(theme.font(weight: .bold))
                }
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .frame(minWidth: 130 * theme.scale, maxWidth: matching.headings ? .infinity : 360 * theme.scale, minHeight: (option == nil && matching.headings ? 40 : 26) * theme.scale, alignment: option == nil ? .center : .leading)
            .background(theme[\.background], in: .rect(cornerRadius: 5))
            .overlay {
                RoundedRectangle(cornerRadius: 5).strokeBorder(
                    isCurrent ? theme[\.accent] : option == nil ? theme[\.navigation] : theme[\.chip],
                    style: StrokeStyle(lineWidth: isCurrent ? 2 : 1, dash: option == nil ? [4, 2.5] : []))
            }
            .contentShape(.rect)
            .fixedSize(horizontal: !matching.headings && option == nil, vertical: false)
            .modifier(DragFromSlot(payload: option.map { OptionPayload(groupID: group.id, label: $0.label, source: number) }))
            .dropDestination(for: String.self) { items, _ in
                items.first.flatMap(OptionPayload.init).map { session.place($0, at: number, in: group, reusable: matching.reusable) } ?? false
            } isTargeted: { isTargeted = $0 }
            // 不用 Button：它会占用鼠标按下，选项就拖不动了。
            .onTapGesture(perform: tap)
            .contextMenu { if option != nil { Button("移除") { session.respond(number, nil) } } }
            .accessibilityElement(children: .ignore)
            .accessibilityAddTraits(.isButton)
            .accessibilityAction(.default, tap)
            .accessibilityLabel("第 \(number) 题")
            .accessibilityValue(option.map { $0.examTitle(showsLetter: true) } ?? "未作答")
            .accessibilityIdentifier("slot-\(number)")
        }
    }

    private func tap() {
        if let picked = session.picked, session.place(picked, at: number, in: group, reusable: matching.reusable) { return }
        // 点已填的空位等于拿起其中的选项，再点别处放下。
        session.picked = option.map { OptionPayload(groupID: group.id, label: $0.label, source: number) }
        session.current = number
    }
}

private struct DragFromSlot: ViewModifier {
    let payload: OptionPayload?

    func body(content: Content) -> some View {
        if let payload { content.draggable(payload.encoded) } else { content }
    }
}

/// 可拖动的选项。不可重复使用的选项放入空位后，原处留白。
struct ExamOptionBank: View {
    @Environment(\.examTheme) private var theme
    @Environment(ExamSession.self) private var session
    let group: QuestionGroup
    let matching: QuestionGroup.Matching

    var body: some View {
        if let theme {
            let used = matching.reusable ? [] : session.chosenLabels(in: group)
            VStack(alignment: .leading, spacing: 9) {
                if let title = group.subtitle { Text(title).font(theme.font(weight: .bold)) }
                ForEach(matching.options, id: \.label) { option in
                    chip(option, theme: theme)
                        .opacity(used.contains(option.label) ? 0 : 1)
                        .allowsHitTesting(!used.contains(option.label))
                        .accessibilityHidden(used.contains(option.label))
                }
            }
            .frame(minWidth: 120, minHeight: 60, alignment: .topLeading)
            .contentShape(.rect)
            // 拖回这里即取消作答。
            .dropDestination(for: String.self) { items, _ in
                guard let payload = items.first.flatMap(OptionPayload.init), payload.groupID == group.id, let source = payload.source else { return false }
                session.respond(source, nil)
                return true
            }
        }
    }

    private func chip(_ option: Option, theme: ExamTheme) -> some View {
        let payload = OptionPayload(groupID: group.id, label: option.label)
        let isPicked = session.picked?.groupID == group.id && session.picked?.label == option.label
        let title = option.examTitle(showsLetter: group.showsOptionLetters)
        let pick = { session.picked = isPicked ? nil : payload }
        return Text(title)
            .font(theme.font(weight: matching.headings ? .bold : .regular))
            .multilineTextAlignment(.leading)
            .fixedSize(horizontal: false, vertical: true)
            .padding(.horizontal, 7)
            .padding(.vertical, 3)
            .background(isPicked ? theme[\.selected] : theme[\.background], in: .rect(cornerRadius: 4))
            .overlay { RoundedRectangle(cornerRadius: 4).strokeBorder(isPicked ? theme[\.accent] : theme[\.chip], lineWidth: isPicked ? 2 : 1) }
            .contentShape(.rect)
            .draggable(payload.encoded)
            .onTapGesture(perform: pick)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(title)
            .accessibilityAddTraits(isPicked ? [.isButton, .isSelected] : .isButton)
            .accessibilityAction(.default, pick)
            .accessibilityIdentifier("chip-\(group.questions[0].number)-\(option.label)")
    }
}

/// 地图题和段落定位题：字母为列、题目为行的单选表格。
struct ExamMatrix: View {
    @Environment(\.examTheme) private var theme
    @Environment(ExamSession.self) private var session
    let group: QuestionGroup
    let options: [Option]

    var body: some View {
        if let theme {
            SpanTableLayout(columns: options.count + 1, rows: group.questions.count + 1, minimumColumnWidth: 30) {
                cell(row: 0, column: 0, theme: theme) { Color.clear.frame(height: 1) }
                ForEach(Array(options.enumerated()), id: \.element.label) { column, option in
                    cell(row: 0, column: column + 1, theme: theme) { Text(option.examTitle(showsLetter: true)).font(theme.font(weight: .bold)) }
                }
                ForEach(Array(group.questions.enumerated()), id: \.element.number) { row, question in
                    cell(row: row + 1, column: 0, alignment: .leading, theme: theme) { QuestionPrompt(question: question) }.id(question.number)
                    ForEach(Array(options.enumerated()), id: \.element.label) { column, option in
                        cell(row: row + 1, column: column + 1, theme: theme) { choice(option, question: question) }
                    }
                }
            }
        }
    }

    private func choice(_ option: Option, question: Question) -> some View {
        let isSelected = session.responses[question.number] == option.label
        return Button { session.respond(question.number, option.label) } label: {
            ExamMark(isSelected: isSelected, isMultiple: false).frame(minWidth: 18, maxWidth: .infinity, minHeight: 24, maxHeight: .infinity).contentShape(.rect)
        }
        .buttonStyle(.plain)
        .accessibilityLabel(option.label)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier("option-\(question.number)-\(option.label)")
    }

    private func cell(row: Int, column: Int, alignment: Alignment = .center, theme: ExamTheme, @ViewBuilder content: () -> some View) -> some View {
        content()
            .padding(6)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: alignment)
            .overlay { Rectangle().strokeBorder(theme[\.text], lineWidth: 0.5) }
            .layoutValue(key: SpanTableLayout.Placement.self, value: .init(row: row, column: column, rowSpan: 1, columnSpan: 1))
    }
}

extension Option {
    /// 机考界面通常只显示选项文字。
    func examTitle(showsLetter: Bool) -> String {
        if text.isEmpty || text == label { return label }
        return showsLetter ? "\(label)  \(text)" : text
    }
}
