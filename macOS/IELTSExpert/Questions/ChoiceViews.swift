import IELTSPackKit
import SwiftUI

/// An option row shared by single and multiple choice.
struct ChoiceRow: View {
    enum Mark { case none, correct, wrong }

    let option: Option
    let isSelected: Bool
    let isMultiple: Bool
    let mark: Mark
    let isEnabled: Bool
    let identifier: String
    /// Where annotations of the option text are stored.
    let anchor: String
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
                AnnotatedText(option.text, anchor: anchor, onClick: isEnabled ? action : nil).frame(maxWidth: .infinity, alignment: .leading)
                if mark == .correct { Image(systemName: "checkmark").foregroundStyle(.green) }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 6)
            .background(isSelected || mark != .none ? tint.opacity(0.12) : .clear, in: .rect(cornerRadius: 8))
            .contentShape(.rect)
        }
        .buttonStyle(.plain)
        .disabled(!isEnabled)
        .accessibilityLabel(option.menuTitle)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier(identifier)
    }
}

struct SingleChoiceView: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    let question: Question
    let isJudgement: Bool
    /// Exam style only; the native appearance always shows letters.
    let showsLetters: Bool

    var body: some View {
        if theme == nil { native } else { computer }
    }

    private var computer: some View {
        VStack(alignment: .leading, spacing: 8) {
            QuestionPrompt(question: question)
            VStack(spacing: 1) {
                ForEach(question.options, id: \.label) { option in
                    ExamChoiceRow(
                        letter: showsLetters && !isJudgement ? option.label : nil, text: option.text.isEmpty ? option.label : option.text,
                        isSelected: session.responses[question.number] == option.label, isMultiple: false, isEnabled: true,
                        isFirst: option.label == question.options.first?.label, isLast: option.label == question.options.last?.label,
                        identifier: "option-\(question.number)-\(option.label)", anchor: "\(question.id)/option/\(option.label)"
                    ) { session.respond(question.number, option.label) }
                }
            }
        }
    }

    private var native: some View {
        let chosen = session.responses[question.number]
        return VStack(alignment: .leading, spacing: 4) {
            QuestionPrompt(question: question)
            ForEach(question.options, id: \.label) { option in
                ChoiceRow(
                    option: isJudgement ? Option(label: option.text, text: "") : option,
                    isSelected: chosen == option.label, isMultiple: false, mark: mark(option, chosen: chosen), isEnabled: !session.isReview,
                    identifier: "option-\(question.number)-\(option.label)", anchor: "\(question.id)/option/\(option.label)"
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
    @Environment(\.examTheme) private var theme
    let group: QuestionGroup
    let stem: [Inline]
    let options: [Option]

    var body: some View {
        if theme == nil { native } else { computer }
    }

    private var computer: some View {
        let chosen = session.chosenLabels(in: group)
        return VStack(alignment: .leading, spacing: 8) {
            HStack(alignment: .firstTextBaseline, spacing: 4) {
                ExamNumber(marker: group.markers[0])
                AnnotatedText(stem, anchor: "\(group.id)/stem")
            }
            VStack(spacing: 1) {
                ForEach(options, id: \.label) { option in
                    ExamChoiceRow(
                        letter: group.showsOptionLetters ? option.label : nil, text: option.text.isEmpty ? option.label : option.text,
                        isSelected: chosen.contains(option.label), isMultiple: true,
                        // Once the maximum is chosen the other options are disabled, as in the exam.
                        isEnabled: chosen.contains(option.label) || chosen.count < group.questions.count,
                        isFirst: option.label == options.first?.label, isLast: option.label == options.last?.label,
                        identifier: "option-\(group.questions[0].number)-\(option.label)", anchor: "\(group.id)/option/\(option.label)"
                    ) { session.toggle(option.label, in: group) }
                }
            }
        }
    }

    private var native: some View {
        let chosen = session.chosenLabels(in: group)
        let correct = Set(group.questions.flatMap(\.answers))
        return VStack(alignment: .leading, spacing: 4) {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                ForEach(group.questions) { QuestionNumber(number: $0.number) }
                AnnotatedText(stem, anchor: "\(group.id)/stem")
            }
            ForEach(options, id: \.label) { option in
                ChoiceRow(
                    option: option, isSelected: chosen.contains(option.label), isMultiple: true,
                    mark: !session.isReview ? .none : correct.contains(option.label) ? .correct : chosen.contains(option.label) ? .wrong : .none,
                    isEnabled: !session.isReview && (chosen.contains(option.label) || chosen.count < group.questions.count),
                    identifier: "option-\(group.questions[0].number)-\(option.label)", anchor: "\(group.id)/option/\(option.label)"
                ) { session.toggle(option.label, in: group) }
            }
            .padding(.leading, 28)
            if !session.isReview {
                Text("\(chosen.count) / \(group.questions.count) selected").font(.caption).foregroundStyle(.secondary).padding(.leading, 28)
            }
        }
    }
}

/// Map and paragraph-locating questions: one line per question with letters to click.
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
