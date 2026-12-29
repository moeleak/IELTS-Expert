import IELTSCore
import SwiftUI

/// The text field of a blank. Shows the question number until it gets the cursor, and the result and the correct answer during review.
struct BlankField: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    @Environment(\.isEnabled) private var isEnabled
    /// Restoring the cursor after closing the exam options must not change the current question.
    @State private var isCovered = false
    let number: Int
    let focus: FocusState<Int?>.Binding

    private var isFocused: Bool { focus.wrappedValue == number }

    // The field reads the answer again on Return, before the next update of this view.
    private var answer: Binding<String> {
        Binding(get: { session.responses[number] ?? "" }, set: { session.type($0, in: number, hasCursor: isFocused) })
    }

    var body: some View {
        if session.isReview {
            AnswerBadge(number: number)
        } else {
            Group {
                if theme != nil { ExamBlank(number: number, answer: answer, isFocused: isFocused) } else { field }
            }
            .focused(focus, equals: number)
            .onSubmit { session.move(by: 1, from: number) }
            .onChange(of: isFocused) {
                if isFocused, !isCovered { session.current = number }
                isCovered = !isFocused && !isEnabled
            }
            .onChange(of: session.focusRequest) { _, request in if request.number == number { focus.wrappedValue = number } }
            .accessibilityLabel("Question \(number)")
            .accessibilityIdentifier("blank-\(number)")
        }
    }

    private var field: some View {
        TextField("", text: answer, prompt: isFocused ? nil : Text("\(number)"))
            .textFieldStyle(.plain)
            .multilineTextAlignment(.center)
            .autocorrectionDisabled()
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .modifier(AnswerWidth(answer: session.responses[number] ?? "", font: .systemFont(ofSize: textSize), minimum: 150))
            .background(.background, in: .rect(cornerRadius: 6))
            .overlay {
                RoundedRectangle(cornerRadius: 6)
                    .strokeBorder(isFocused ? AnyShapeStyle(.tint) : AnyShapeStyle(.separator), lineWidth: isFocused ? 2 : 1)
            }
    }
}

/// Keyboard navigation within the visible part of an exam.
struct BlankNavigation: ViewModifier {
    let focus: FocusState<Int?>.Binding
    let numbers: [Int]

    func body(content: Content) -> some View {
        // AppKit sends Shift-Tab as the backtab character.
        let number = focus.wrappedValue
        content.onKeyPress(keys: [.tab, KeyEquivalent("\u{19}")]) { key in
            guard let number else { return .ignored }
            return tab(key, from: number)
        }
    }

    /// AppKit orders fields by their position, which changes as the text in a table wraps.
    private func tab(_ key: KeyPress, from number: Int) -> KeyPress.Result {
        guard key.modifiers.isDisjoint(with: [.command, .control, .option]) else { return .ignored }
        let editor = (NSApp.currentEvent?.window ?? NSApp.keyWindow)?.firstResponder as? NSTextView
        guard editor?.hasMarkedText() != true else { return .ignored }
        let backwards = key.modifiers.contains(.shift)
        guard let index = numbers.firstIndex(of: number) else { return .ignored }
        let next = index + (backwards ? -1 : 1)
        if numbers.indices.contains(next) {
            focus.wrappedValue = numbers[next]
        } else if let field = editor?.delegate as? NSTextField, let window = field.window {
            // Leave the pane at either end, even if the last question isn't the last field on screen.
            var edge = field
            while let other = (backwards ? edge.previousValidKeyView : edge.nextValidKeyView) as? NSTextField,
                  other.enclosingScrollView === field.enclosingScrollView {
                if other === field {
                    focus.wrappedValue = backwards ? numbers.last : numbers.first
                    return .handled
                }
                edge = other
            }
            if backwards { window.selectKeyView(preceding: edge) } else { window.selectKeyView(following: edge) }
        } else {
            return .ignored
        }
        return .handled
    }
}

/// Lets a field with a padding of 8 points grow with a long answer, which would otherwise be cut off. The computer-delivered exam does the same.
struct AnswerWidth: ViewModifier {
    let answer: String
    let font: NSFont
    let minimum: CGFloat

    func body(content: Content) -> some View {
        let text = (answer as NSString).size(withAttributes: [.font: font]).width
        // The padding, and the room that the field keeps for its cursor.
        let width = max(minimum, text.rounded(.up) + 24)
        content.frame(minWidth: 0, idealWidth: width, maxWidth: width)
    }
}

/// Replaces the field during review: the user's answer, plus the correct one when it is wrong.
struct AnswerBadge: View {
    @Environment(ExamSession.self) private var session
    let number: Int

    var body: some View {
        let isCorrect = session.grade?.results[number] ?? false
        let response = session.responses[number] ?? ""
        Button { session.current = number } label: {
            HStack(spacing: 6) {
                Text("\(number)").font(.caption.monospacedDigit().bold()).foregroundStyle(.secondary).fixedSize()
                FlowLayout(lineSpacing: 2) {
                    Group {
                        if response.isEmpty {
                            Text("Not answered").foregroundStyle(.secondary)
                        } else {
                            Text(response).strikethrough(!isCorrect).foregroundStyle(isCorrect ? .green : .red)
                        }
                    }
                    .layoutValue(key: FlowLayout.SpaceAfter.self, value: 6)
                    if !isCorrect, let question = session.question(number) {
                        Text(question.answers.joined(separator: " / ")).bold().foregroundStyle(.green)
                    }
                }
                .multilineTextAlignment(.leading)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background((isCorrect ? Color.green : .red).opacity(0.12), in: .rect(cornerRadius: 6))
            .overlay { if session.current == number { RoundedRectangle(cornerRadius: 6).strokeBorder(.tint, lineWidth: 1.5) } }
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier("answer-\(number)")
        .accessibilityLabel(isCorrect ? "Question \(number), correct" : "Question \(number), incorrect")
    }
}
