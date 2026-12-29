import IELTSCore
import SwiftUI

/// A listening or reading attempt. Answering uses the exam or native appearance according to the settings; reviews are always native.
struct ExamScreen: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage(ExamAppearance.key) private var appearance = ExamAppearance.computer
    @State private var isConfirmingLeave = false
    /// Play was clicked. The notice goes away before the sound starts, which takes a moment.
    @State private var isStarting = false
    @State private var optionDrag = OptionDragContext()
    let run: ExamRun

    private var session: ExamSession { run.session }
    private var usesComputerStyle: Bool { appearance == .computer && !session.isReview }
    /// Listening in the exam style starts with a click on Play.
    private var isWaiting: Bool { !isStarting && run.isWaiting(in: appearance.core) }

    var body: some View {
        Group {
            if usesComputerStyle {
                ComputerExamView(run: run, isWaiting: isWaiting, onStart: { isStarting = true }, onExit: leave)
            } else {
                NativeExamView(run: run, onExit: leave)
            }
        }
        .environment(session)
        .environment(optionDrag)
        .overlay { OptionDragOverlay(drag: optionDrag).allowsHitTesting(false) }
        .navigationTitle(run.title)
        // The menu commands must not work behind the notice that waits for Play.
        .focusedSceneValue(\.examRun, isWaiting ? nil : run)
        .focusedSceneValue(\.audioPlayer, run.canControlAudio(in: appearance.core) ? run.audio : nil)
        .task(id: isWaiting) {
            guard !isWaiting else { return }
            if isStarting { run.play() } else { run.start() }
            isStarting = false
        }
        .task { await run.runClock() }
        .ending(run)
        .sheet(isPresented: $isConfirmingLeave) {
            ConfirmationSheet.leaving(message: String(localized: "Save it to continue from this point later in History."), confirmTitle: String(localized: "Save and Leave"), onConfirm: navigator.close) {
                run.discard()
                navigator.close()
            }
        }
    }

    private func leave() {
        if run.asksBeforeLeaving { isConfirmingLeave = true } else { navigator.close() }
    }
}

/// The native macOS screen, also used for every review.
private struct NativeExamView: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    /// Nil until the user has clicked the button. Then it comes together with the review: a moment later, the panes would already have their widths.
    @State private var inspectorChoice: Bool?
    @State private var isConfirmingSubmit = false
    let run: ExamRun
    let onExit: () -> Void

    private var session: ExamSession { run.session }
    private var showsInspector: Bool { inspectorChoice ?? session.isReview }

    var body: some View {
        VStack(spacing: 0) {
            if let audio = run.audio {
                AudioBar(audio: audio, mock: run.isLiveMock ? run : nil)
                    // A review has nothing to type.
                    .background { if session.isReview { SpaceBar { audio.toggle() } } }
                Divider()
            }
            panes
            Divider()
            NumberStrip(session: session)
        }
        .font(.system(size: textSize))
        .sidePanel(isPresented: showsInspector) { ExplanationPanel(run: run) }
        .navigationSubtitle(run.summary)
        .toolbar { toolbar }
        .sheet(isPresented: $isConfirmingSubmit) { SubmitSheet(session: session) { run.submit() } }
    }

    private var panes: some View {
        HSplitView {
            if let passage = session.unit.passage {
                PassageView(unit: session.unit, passage: passage).modifier(SplitPane.leading)
            } else if session.isReview, let transcript = run.transcripts[session.unit.id] {
                TranscriptPane(run: run, transcript: transcript).modifier(SplitPane.leading)
            }
            QuestionsPane(unit: session.unit).modifier(SplitPane.trailing)
        }
        .annotatable(unitID: session.unit.id)
        .id(session.unit.id)
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .navigation) {
            Button("Back", systemImage: "chevron.left", action: onExit)
                .help("Back")
                .accessibilityIdentifier("close-activity")
        }
        if !session.isReview {
            ToolbarClock(clock: ClockLabel(
                seconds: session.remaining ?? session.elapsed, isUrgent: session.remaining.map { $0 < 300 } ?? false,
                label: session.remaining == nil ? String(localized: "Time used") : String(localized: "Time remaining")))
        }
        ToolbarItem { TextSizeButton() }
        ToolbarGap()
        if session.isReview {
            if run.canRetake {
                ToolbarItem {
                    Button("Retake", systemImage: "arrow.counterclockwise") {
                        // This attempt is submitted, so practising again starts a new one. Close it first, because it may have been opened in the same way.
                        navigator.close()
                        let id = session.unit.id
                        Task { navigator.open(.practice(unitId: id)) }
                    }
                    .help("Retake")
                    .accessibilityIdentifier("retake")
                }
            }
            ToolbarItem { Button("Explanation", systemImage: "sidebar.trailing") { inspectorChoice = !showsInspector }.help("Show or hide explanations") }
        } else {
            ToolbarItem(placement: .primaryAction) {
                SubmitButton(title: String(localized: "Submit"), progress: Double(session.answeredCount) / Double(max(1, session.numbers.count))) { isConfirmingSubmit = true }
            }
        }
    }
}

/// A check before submitting: lists unanswered and flagged questions; click a number to jump to it.
private struct SubmitSheet: View {
    @Environment(\.dismiss) private var dismiss
    let session: ExamSession
    let onSubmit: () -> Void

    var body: some View {
        let missing = session.numbers.filter { !session.isAnswered($0) }
        let total = session.numbers.count
        ConfirmationSheet(
            title: missing.isEmpty ? String(localized: "All questions answered") : String(localized: "\(missing.count) unanswered"),
            message: session.remaining.map { String(localized: "\($0.clock) remaining") } ?? String(localized: "Time used: \(session.elapsed.clock)"),
            progress: Double(total - missing.count) / Double(max(1, total)), progressText: "\(total - missing.count)/\(total)",
            confirmTitle: String(localized: "Submit"), cancelTitle: String(localized: "Keep Working"), onConfirm: onSubmit
        ) {
            if !missing.isEmpty { chips(String(localized: "Not answered"), numbers: missing, symbol: "circle.dashed") }
            if !session.flagged.isEmpty { chips(String(localized: "Flagged"), numbers: session.flagged.sorted(), symbol: "flag.fill") }
        }
    }

    private func chips(_ title: String, numbers: [Int], symbol: String) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Label(title, systemImage: symbol).font(.caption.bold()).foregroundStyle(.secondary)
            FlowLayout {
                ForEach(numbers, id: \.self) { number in
                    Button {
                        dismiss()
                        session.go(to: number)
                    } label: {
                        Text("\(number)").font(.callout.monospacedDigit()).frame(width: 30, height: 24).background(.quaternary.opacity(0.6), in: .rect(cornerRadius: 6)).contentShape(.rect)
                    }
                    .buttonStyle(.plain)
                    .help("Go to question \(number)")
                    .layoutValue(key: FlowLayout.SpaceAfter.self, value: 6)
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

struct QuestionsPane: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    @FocusState private var focusedBlank: Int?
    let unit: ExamUnit
    /// In the exam style, the listening instructions scroll with the questions.
    var showsBanner = false

    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: theme == nil ? 32 : 52) {
                    if showsBanner { ExamBanner(part: unit.part, text: unit.instructions.attributed).padding(.bottom, -24) }
                    if theme == nil, !unit.instructions.isEmpty { Text(unit.instructions.attributed).foregroundStyle(.secondary) }
                    ForEach(unit.groups) { QuestionGroupView(group: $0, focusedBlank: $focusedBlank) }
                }
                .padding(.horizontal, theme == nil ? 24 : 16)
                .padding(.vertical, theme != nil && showsBanner ? 16 : 24)
                // The exam style has arrows in the bottom-right corner. Leave room so that the last question can scroll above them.
                .padding(.bottom, theme == nil ? 0 : 96)
                .frame(maxWidth: theme == nil ? 900 : .infinity, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
            .modifier(BlankNavigation(focus: $focusedBlank, numbers: blankNumbers))
            .task(id: session.focusRequest) {
                guard let number = session.focusRequest.number, let target = scrollTarget(number) else { return }
                withAnimation { proxy.scrollTo(target, anchor: .center) }
            }
        }
        .background(theme.map { AnyShapeStyle($0[\.background]) } ?? AnyShapeStyle(.background))
        .accessibilityIdentifier("questions")
    }

    private var blankNumbers: [Int] {
        guard !session.isReview else { return [] }
        return unit.groups.flatMap { group -> [Int] in
            guard case .completion = group.body else { return [] }
            return group.questions.map(\.number)
        }
    }

    /// The numbers of a multiple-choice question share one view.
    private func scrollTarget(_ number: Int) -> Int? {
        guard let group = unit.groups.first(where: { $0.questions.contains { $0.number == number } }) else { return nil }
        if case .multiChoice = group.body { return group.questions[0].number }
        return number
    }
}

/// The strip of question numbers. A mock exam only expands the current part.
struct NumberStrip: View {
    let session: ExamSession

    var body: some View {
        HStack(spacing: 12) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 16) {
                    ForEach(Array(session.units.enumerated()), id: \.element.id) { index, unit in
                        if index == session.unitIndex {
                            HStack(spacing: 4) {
                                if session.units.count > 1 { Text("\(session.subject.partName()) \(unit.part)").font(.callout.bold()).padding(.trailing, 4) }
                                ForEach(unit.questions) { NumberButton(session: session, number: $0.number) }
                            }
                        } else {
                            Button { session.show(unit: index) } label: {
                                Text("\(session.subject.partName()) \(unit.part)  \(session.answeredCount(in: unit))/\(unit.questions.count)").font(.callout)
                            }
                            .buttonStyle(.bordered)
                            .accessibilityIdentifier("part-\(index + 1)")
                        }
                    }
                }
                .padding(.vertical, 10)
                .padding(.leading, 16)
            }
            if !session.isReview, let current = session.current {
                Button { session.toggleFlag(current) } label: {
                    Label("Flag", systemImage: session.flagged.contains(current) ? "flag.fill" : "flag")
                }
                .help("Flag this question to check later (⌘D)")
            }
            Button("Previous Question", systemImage: "chevron.left") { session.move(by: -1) }.labelStyle(.iconOnly)
            Button("Next Question", systemImage: "chevron.right") { session.move(by: 1) }.labelStyle(.iconOnly).padding(.trailing, 16)
        }
        .font(.body)
        .background(.bar)
    }
}

private struct NumberButton: View {
    let session: ExamSession
    let number: Int

    var body: some View {
        let isAnswered = session.isAnswered(number)
        let isFlagged = session.flagged.contains(number)
        let isCurrent = session.current == number
        let tint: Color = session.grade.map { $0.results[number] == true ? .green : .red } ?? .accentColor
        let isFilled = isAnswered || session.isReview
        Button { session.go(to: number) } label: {
            Text("\(number)")
                .font(.callout.monospacedDigit())
                .frame(width: 28, height: 26)
                .background(isFilled ? AnyShapeStyle(tint.opacity(0.2)) : AnyShapeStyle(.quaternary.opacity(0.4)), in: .rect(cornerRadius: 6))
                .overlay { if isCurrent { RoundedRectangle(cornerRadius: 6).strokeBorder(tint, lineWidth: 2) } }
                .overlay(alignment: .topTrailing) {
                    if isFlagged { Image(systemName: "flag.fill").font(.system(size: 8)).foregroundStyle(.orange).offset(x: 2, y: -2) }
                }
        }
        .buttonStyle(.plain)
        .accessibilityLabel("Question \(number)")
        .accessibilityValue(state(isAnswered: isAnswered, isFlagged: isFlagged))
        .accessibilityAddTraits(isCurrent ? .isSelected : [])
        .accessibilityIdentifier("number-\(number)")
    }

    private func state(isAnswered: Bool, isFlagged: Bool) -> String {
        if let grade = session.grade { return grade.results[number] == true ? String(localized: "Correct") : String(localized: "Incorrect") }
        return answerState(isAnswered: isAnswered, isFlagged: isFlagged)
    }
}
