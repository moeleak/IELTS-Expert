import IELTSPackKit
import SwiftUI

/// 单选和多选共用的一行选项。
struct ChoiceRow: View {
    enum Mark { case none, correct, wrong }

    let option: Option
    let isSelected: Bool
    let isMultiple: Bool
    let mark: Mark
    let isEnabled: Bool
    let identifier: String
    let action: () -> Void

    private var symbol: String {
        switch (isMultiple, isSelected) {
        case (true, true): "checkmark.square.fill"
        case (true, false): "square"
        case (false, true): "largecircle.fill.circle"
        case (false, false): "circle"
        }
    }

    private var tint: Color {
        switch mark {
        case .correct: .green
        case .wrong: .red
        case .none: isSelected ? .accentColor : .secondary
        }
    }

    var body: some View {
        Button(action: action) {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                Image(systemName: symbol).foregroundStyle(tint)
                Text(option.label).bold()
                Text(option.text).frame(maxWidth: .infinity, alignment: .leading)
                if mark == .correct { Image(systemName: "checkmark").foregroundStyle(.green) }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 6)
            .background(isSelected || mark != .none ? tint.opacity(0.12) : .clear, in: .rect(cornerRadius: 8))
            .contentShape(.rect)
        }
        .buttonStyle(.plain)
        .disabled(!isEnabled)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier(identifier)
    }
}

struct SingleChoiceView: View {
    @Environment(ExamSession.self) private var session
    let question: Question
    let isJudgement: Bool

    var body: some View {
        let chosen = session.responses[question.number]
        VStack(alignment: .leading, spacing: 4) {
            QuestionPrompt(question: question)
            ForEach(question.options, id: \.label) { option in
                ChoiceRow(
                    option: isJudgement ? Option(label: option.text, text: "") : option,
                    isSelected: chosen == option.label, isMultiple: false, mark: mark(option, chosen: chosen), isEnabled: !session.isReview,
                    identifier: "option-\(question.number)-\(option.label)"
                ) { session.respond(question.number, chosen == option.label ? nil : option.label) }
            }
            .padding(.leading, 28)
        }
    }

    private func mark(_ option: Option, chosen: String?) -> ChoiceRow.Mark {
        guard session.isReview else { return .none }
        if question.answers.contains(option.label) { return .correct }
        return chosen == option.label ? .wrong : .none
    }
}

struct MultiChoiceView: View {
    @Environment(ExamSession.self) private var session
    let group: QuestionGroup
    let stem: [Inline]
    let options: [Option]

    var body: some View {
        let chosen = session.chosenLabels(in: group)
        let correct = Set(group.questions.flatMap(\.answers))
        VStack(alignment: .leading, spacing: 4) {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                ForEach(group.questions) { QuestionNumber(number: $0.number) }
                Text(stem.attributed).textSelection(.enabled)
            }
            ForEach(options, id: \.label) { option in
                ChoiceRow(
                    option: option, isSelected: chosen.contains(option.label), isMultiple: true,
                    mark: !session.isReview ? .none : correct.contains(option.label) ? .correct : chosen.contains(option.label) ? .wrong : .none,
                    isEnabled: !session.isReview && (chosen.contains(option.label) || chosen.count < group.questions.count),
                    identifier: "option-\(group.questions[0].number)-\(option.label)"
                ) { session.toggle(option.label, in: group) }
            }
            .padding(.leading, 28)
            if !session.isReview {
                Text("已选 \(chosen.count) / \(group.questions.count)").font(.caption).foregroundStyle(.secondary).padding(.leading, 28)
            }
        }
    }
}

/// 地图题和段落定位题：每题一行，直接点字母。
struct LabellingView: View {
    @Environment(ExamSession.self) private var session
    let group: QuestionGroup
    let options: [Option]

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            ForEach(group.questions) { question in
                VStack(alignment: .leading, spacing: 6) {
                    QuestionPrompt(question: question)
                    FlowLayout(lineSpacing: 6) {
                        ForEach(options, id: \.label) { option in
                            letter(option, question: question).layoutValue(key: FlowLayout.SpaceAfter.self, value: 6)
                        }
                    }
                    .padding(.leading, 28)
                }
                .id(question.number)
            }
        }
    }

    private func letter(_ option: Option, question: Question) -> some View {
        let isSelected = session.responses[question.number] == option.label
        let isAnswer = session.isReview && question.answers.contains(option.label)
        let tint: Color = isAnswer ? .green : session.isReview && isSelected ? .red : .accentColor
        let isFilled = isSelected || isAnswer
        return Button { session.respond(question.number, isSelected ? nil : option.label) } label: {
            Text(option.menuTitle)
                .fontWeight(.medium)
                .frame(minWidth: 18)
                .padding(.horizontal, 6)
                .padding(.vertical, 4)
                .foregroundStyle(isFilled ? AnyShapeStyle(.white) : AnyShapeStyle(.primary))
                .background(isFilled ? AnyShapeStyle(tint) : AnyShapeStyle(.quaternary.opacity(0.5)), in: .rect(cornerRadius: 6))
        }
        .buttonStyle(.plain)
        .disabled(session.isReview)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier("option-\(question.number)-\(option.label)")
    }
}
