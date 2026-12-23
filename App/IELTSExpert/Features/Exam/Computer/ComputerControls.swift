import IELTSPackKit
import SwiftUI

/// A question number. The current question has a blue frame.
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
                .accessibilityLabel("Question \(marker.label)")
        }
    }
}

/// A row of a single- or multiple-choice question. The whole row changes colour when chosen.
struct ExamChoiceRow: View {
    @Environment(\.examTheme) private var theme
    @State private var isHovering = false
    /// Only shown when the question asks for a letter.
    let letter: String?
    let text: String
    let isSelected: Bool
    let isMultiple: Bool
    let isEnabled: Bool
    /// The outer corners of the list are rounded.
    let isFirst: Bool
    let isLast: Bool
    let identifier: String
    /// Where annotations of the option text are stored.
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
                .background(
                    isSelected ? theme[\.selected] : isHovering && isEnabled ? theme[\.hover] : .clear,
                    in: .rect(topLeadingRadius: isFirst ? 3 : 0, bottomLeadingRadius: isLast ? 3 : 0, bottomTrailingRadius: isLast ? 3 : 0, topTrailingRadius: isFirst ? 3 : 0))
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

/// The radio button or checkbox.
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

/// A blank. Shows the bold question number in the centre while it is empty and doesn't have the cursor.
struct ExamBlank: View {
    @Environment(\.examTheme) private var theme
    @Environment(\.isEnabled) private var isEnabled
    @Environment(ExamSession.self) private var session
    @FocusState private var isFocused: Bool
    /// The options took the cursor away. Getting it back must not change the current question.
    @State private var isCovered = false
    let number: Int

    var body: some View {
        if let theme {
            // Read the answer from the session, not from the last update of this view: the field asks for it again when Return is pressed.
            TextField("", text: Binding(get: { session.responses[number] ?? "" }, set: { session.type($0, in: number, hasCursor: isFocused) }))
                .textFieldStyle(.plain)
                .font(theme.font())
                .autocorrectionDisabled()
                .focused($isFocused)
                .padding(.horizontal, 8)
                .frame(width: 140 * theme.scale, height: 24 * theme.scale)
                .background(theme[\.background], in: .rect(cornerRadius: 3))
                .overlay { if session.responses[number] == nil, !isFocused { Text("\(number)").font(theme.font(weight: .bold)).allowsHitTesting(false).accessibilityHidden(true) } }
                .overlay {
                    RoundedRectangle(cornerRadius: 3)
                        .strokeBorder(session.current == number ? theme[\.accent] : theme[\.control], lineWidth: session.current == number ? 2 : 1)
                }
                .onSubmit { session.move(by: 1, from: number) }
                .onChange(of: isFocused) {
                    if isFocused, !isCovered { session.current = number }
                    isCovered = !isFocused && !isEnabled
                }
                .onChange(of: session.focusRequest) { _, request in if request.number == number { isFocused = true } }
                .accessibilityLabel("Question \(number)")
                .accessibilityIdentifier("blank-\(number)")
        }
    }
}

/// The dashed gap of a matching question. Drag an option in, or click an option and then the gap.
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
            // Not a Button: it would capture the mouse-down and make the option impossible to drag.
            .onTapGesture(perform: tap)
            .contextMenu { if option != nil { Button("Remove") { session.respond(number, nil) } } }
            .accessibilityElement(children: .ignore)
            .accessibilityAddTraits(.isButton)
            .accessibilityAction(.default, tap)
            .accessibilityLabel("Question \(number)")
            .accessibilityValue(option.map { $0.examTitle(showsLetter: true) } ?? String(localized: "Not answered"))
            .accessibilityIdentifier("slot-\(number)")
        }
    }

    private func tap() {
        if let picked = session.picked, session.place(picked, at: number, in: group, reusable: matching.reusable) { return }
        // Clicking a filled gap picks its option up; click another gap to put it down.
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

/// Draggable options. An option that can be used only once leaves an empty space behind.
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
            // Dragging an option back here clears the answer.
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

/// Map and paragraph-locating questions: a table of radio buttons with letters as columns and questions as rows.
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
    /// The exam usually shows only the text of an option.
    func examTitle(showsLetter: Bool) -> String {
        if text.isEmpty || text == label { return label }
        return showsLetter ? "\(label)  \(text)" : text
    }
}
