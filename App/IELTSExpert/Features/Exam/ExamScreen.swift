import IELTSPackKit
import SwiftUI

/// A listening or reading attempt. Answering uses the exam or native appearance according to the settings; reviews are always native.
struct ExamScreen: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage(ExamAppearance.key) private var appearance = ExamAppearance.computer
    @State private var isConfirmingLeave = false
    @State private var hasStarted = false
    let run: ExamRun

    private var session: ExamSession { run.session }
    private var usesComputerStyle: Bool { appearance == .computer && !session.isReview }
    /// Listening in the exam style starts with a click on Play.
    private var isWaiting: Bool { usesComputerStyle && run.audio != nil && !hasStarted }

    var body: some View {
        Group {
            if usesComputerStyle {
                ComputerExamView(run: run, isWaiting: isWaiting, onStart: start, onExit: leave)
            } else {
                NativeExamView(run: run, onExit: leave)
            }
        }
        .environment(session)
        .navigationTitle(run.title)
        .focusedSceneValue(\.examRun, run)
        .focusedSceneValue(\.audioPlayer, run.isLiveMock ? nil : run.audio)
        .task(id: isWaiting) {
            guard !isWaiting else { return }
            hasStarted = true
            await run.runClock()
        }
        .onChange(of: session.responses) { run.save() }
        .onChange(of: session.flagged) { run.save() }
        .onChange(of: session.unitIndex) { if session.isReview { run.audio?.select(unit: session.unitIndex) } }
        .onChange(of: run.audio?.trackIndex) { if run.isLiveMock, let unit = run.audio?.currentUnit { session.show(unit: unit) } }
        .onDisappear {
            run.audio?.pause()
            run.save()
        }
        .sheet(isPresented: $isConfirmingLeave) {
            ConfirmationSheet.leaving(message: "保存后可以在“历史”中从当前位置继续。", confirmTitle: "保存并离开", onConfirm: navigator.close) {
                run.discard()
                navigator.close()
            }
        }
    }

    private func start() {
        hasStarted = true
        // The clock starts playback in a mock exam; a practice starts here.
        if !run.isLiveMock { run.audio?.play() }
    }

    private func leave() {
        if run.isLiveMock, hasStarted { isConfirmingLeave = true } else { navigator.close() }
    }
}

/// The native macOS screen, also used for every review.
private struct NativeExamView: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    @State private var showsInspector = false
    @State private var isConfirmingSubmit = false
    let run: ExamRun
    let onExit: () -> Void

    private var session: ExamSession { run.session }

    var body: some View {
        VStack(spacing: 0) {
            if let audio = run.audio {
                AudioBar(audio: audio, isLocked: run.isLiveMock)
                Divider()
            }
            panes
            Divider()
            NumberStrip(session: session)
        }
        .font(.system(size: textSize))
        .inspector(isPresented: $showsInspector) {
            ExplanationPanel(run: run).inspectorColumnWidth(min: 260, ideal: 320, max: 480)
        }
        .navigationSubtitle(subtitle)
        .toolbar { toolbar }
        .onChange(of: session.isReview, initial: true) { showsInspector = session.isReview }
        .sheet(isPresented: $isConfirmingSubmit) { SubmitSheet(session: session) { run.submit() } }
    }

    private var subtitle: String {
        if session.isReview {
            guard run.showsScore, let grade = session.grade else { return "查看解析" }
            return "答对 \(grade.correct) / \(grade.total)" + (run.band.map { "，估算 \($0.formatted(.number.precision(.fractionLength(1))))" } ?? "")
        }
        return "\(session.subject.partName) \(session.unit.part)，已答 \(session.answeredCount) / \(session.numbers.count)"
    }

    private var panes: some View {
        HSplitView {
            if let passage = session.unit.passage {
                PassageView(unit: session.unit, passage: passage)
                    .frame(minWidth: 320, idealWidth: 560, maxWidth: .infinity, maxHeight: .infinity)
            } else if session.isReview, let transcript = run.transcripts[session.unit.id] {
                TranscriptPane(run: run, transcript: transcript)
                    .frame(minWidth: 320, idealWidth: 460, maxWidth: .infinity, maxHeight: .infinity)
            }
            QuestionsPane(unit: session.unit)
                .frame(minWidth: 380, idealWidth: 620, maxWidth: .infinity, maxHeight: .infinity)
        }
        .annotatable(unitID: session.unit.id, packID: run.packID)
        .id(session.unit.id)
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .navigation) {
            Button("返回", systemImage: "chevron.left", action: onExit)
                .help("返回")
                .accessibilityIdentifier("close-activity")
        }
        if !session.isReview {
            ToolbarClock(clock: ClockLabel(
                seconds: session.remaining ?? session.elapsed, isUrgent: session.remaining.map { $0 < 300 } ?? false,
                label: session.remaining == nil ? "已用时间" : "剩余时间"))
        }
        ToolbarItem { TextSizeButton() }
        ToolbarGap()
        if session.isReview {
            if !session.isMock, run.showsScore {
                ToolbarItem {
                    Button("再做一遍", systemImage: "arrow.counterclockwise") {
                        // The last attempt is submitted, so closing and reopening starts a new one.
                        navigator.close()
                        let id = session.unit.id
                        Task { navigator.open(.practice(unitID: id)) }
                    }
                    .help("再做一遍")
                }
            }
            ToolbarItem { Button("解析", systemImage: "sidebar.trailing") { showsInspector.toggle() }.help("显示或隐藏解析") }
        } else {
            ToolbarItem(placement: .primaryAction) {
                SubmitButton(title: "交卷", progress: Double(session.answeredCount) / Double(max(1, session.numbers.count))) { isConfirmingSubmit = true }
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
        let missing = session.numbers.filter { session.responses[$0]?.isEmpty != false }
        let total = session.numbers.count
        ConfirmationSheet(
            title: missing.isEmpty ? "已全部作答" : "还有 \(missing.count) 题没有作答",
            message: session.remaining.map { "剩余时间 \($0.clock)" } ?? "用时 \(session.elapsed.clock)",
            progress: Double(total - missing.count) / Double(max(1, total)), progressText: "\(total - missing.count)/\(total)",
            confirmTitle: "交卷", cancelTitle: "继续作答", onConfirm: onSubmit
        ) {
            if !missing.isEmpty { chips("未作答", numbers: missing, symbol: "circle.dashed") }
            if !session.flagged.isEmpty { chips("已标记", numbers: session.flagged.sorted(), symbol: "flag.fill") }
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
                    .help("跳到第 \(number) 题")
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
    let unit: ExamUnit
    /// In the exam style, the listening instructions scroll with the questions.
    var showsBanner = false

    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: theme == nil ? 32 : 52) {
                    if showsBanner { ExamBanner(part: unit.part, text: unit.instructions.attributed).padding(.bottom, -24) }
                    if theme == nil, !unit.instructions.isEmpty { Text(unit.instructions.attributed).foregroundStyle(.secondary) }
                    ForEach(unit.groups) { QuestionGroupView(group: $0) }
                }
                .padding(.horizontal, theme == nil ? 24 : 16)
                .padding(.vertical, theme != nil && showsBanner ? 16 : 24)
                // The exam style has arrows in the bottom-right corner. Leave room so that the last question can scroll above them.
                .padding(.bottom, theme == nil ? 0 : 96)
                .frame(maxWidth: theme == nil ? 900 : .infinity, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
            .task(id: session.focusRequest) {
                guard let number = session.focusRequest.number, let target = scrollTarget(number) else { return }
                withAnimation { proxy.scrollTo(target, anchor: .center) }
            }
        }
        .background(theme.map { AnyShapeStyle($0[\.background]) } ?? AnyShapeStyle(.background))
        .accessibilityIdentifier("questions")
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
                                if session.units.count > 1 { Text("\(session.subject.partName) \(unit.part)").font(.callout.bold()).padding(.trailing, 4) }
                                ForEach(unit.questions) { NumberButton(session: session, number: $0.number) }
                            }
                        } else {
                            Button { session.show(unit: index) } label: {
                                let answered = unit.questions.count { session.responses[$0.number]?.isEmpty == false }
                                Text("\(session.subject.partName) \(unit.part)  \(answered)/\(unit.questions.count)").font(.callout)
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
                    Label("标记", systemImage: session.flagged.contains(current) ? "flag.fill" : "flag")
                }
                .help("标记此题，稍后检查（⌘D）")
            }
            Button("上一题", systemImage: "chevron.left") { session.move(by: -1) }.labelStyle(.iconOnly)
            Button("下一题", systemImage: "chevron.right") { session.move(by: 1) }.labelStyle(.iconOnly).padding(.trailing, 16)
        }
        .font(.body)
        .background(.bar)
    }
}

private struct NumberButton: View {
    let session: ExamSession
    let number: Int

    var body: some View {
        let isAnswered = session.responses[number]?.isEmpty == false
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
        .accessibilityLabel("第 \(number) 题")
        .accessibilityValue(state(isAnswered: isAnswered, isFlagged: isFlagged))
        .accessibilityIdentifier("number-\(number)")
    }

    private func state(isAnswered: Bool, isFlagged: Bool) -> String {
        if let grade = session.grade { return grade.results[number] == true ? "正确" : "错误" }
        return (isAnswered ? "已答" : "未答") + (isFlagged ? "，已标记" : "")
    }
}
