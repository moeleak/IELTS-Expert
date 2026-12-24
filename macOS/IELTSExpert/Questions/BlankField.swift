import IELTSCore
import SwiftUI

/// The text field of a blank. Shows the question number until it gets the cursor, and the result and the correct answer during review.
struct BlankField: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    @FocusState private var isFocused: Bool
    let number: Int

    var body: some View {
        if session.isReview { AnswerBadge(number: number) } else if theme != nil { ExamBlank(number: number) } else { field }
    }

    private var field: some View {
        TextField("", text: Binding(get: { session.responses[number] ?? "" }, set: { session.type($0, in: number, hasCursor: isFocused) }), prompt: isFocused ? nil : Text("\(number)"))
            .textFieldStyle(.plain)
            .multilineTextAlignment(.center)
            .autocorrectionDisabled()
            .focused($isFocused)
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .modifier(AnswerWidth(answer: session.responses[number] ?? "", font: .systemFont(ofSize: textSize), minimum: 150))
            .background(.background, in: .rect(cornerRadius: 6))
            .overlay {
                RoundedRectangle(cornerRadius: 6)
                    .strokeBorder(isFocused ? AnyShapeStyle(.tint) : AnyShapeStyle(.separator), lineWidth: isFocused ? 2 : 1)
            }
            .onSubmit { session.move(by: 1, from: number) }
            .onChange(of: isFocused) { if isFocused { session.current = number } }
            .onChange(of: session.focusRequest) { _, request in if request.number == number { isFocused = true } }
            .accessibilityLabel("Question \(number)")
            .accessibilityIdentifier("blank-\(number)")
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
        content.frame(minWidth: minimum, idealWidth: width, maxWidth: width)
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
                Text("\(number)").font(.caption.monospacedDigit().bold()).foregroundStyle(.secondary)
                if response.isEmpty {
                    Text("Not answered").foregroundStyle(.secondary)
                } else {
                    Text(response).strikethrough(!isCorrect).foregroundStyle(isCorrect ? .green : .red)
                }
                if !isCorrect, let question = session.question(number) {
                    Text(question.answers.joined(separator: " / ")).bold().foregroundStyle(.green)
                }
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
