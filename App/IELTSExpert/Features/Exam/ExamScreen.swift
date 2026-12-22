import IELTSPackKit
import SwiftUI

struct ExamScreen: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage("TextSize") private var textSize = 14.0
    @State private var showsInspector = false
    @State private var isConfirmingSubmit = false
    @State private var isConfirmingLeave = false
    let run: ExamRun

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
        .environment(session)
        .inspector(isPresented: $showsInspector) {
            ExplanationPanel(run: run)
                .environment(session)
                .inspectorColumnWidth(min: 260, ideal: 320, max: 480)
        }
        .navigationTitle(run.title)
        .navigationSubtitle(subtitle)
        .toolbar { toolbar }
        .focusedSceneValue(\.examRun, run)
        .focusedSceneValue(\.audioPlayer, run.isLiveMock ? nil : run.audio)
        .task { await run.runClock() }
        .onChange(of: session.responses) { run.save() }
        .onChange(of: session.flagged) { run.save() }
        .onChange(of: session.isReview, initial: true) { showsInspector = session.isReview }
        .onChange(of: session.unitIndex) { if session.isReview { run.audio?.select(unit: session.unitIndex) } }
        .onChange(of: run.audio?.trackIndex) { if run.isLiveMock, let unit = run.audio?.currentUnit { session.show(unit: unit) } }
        .onDisappear {
            run.audio?.pause()
            run.save()
        }
        .confirmationDialog(submitTitle, isPresented: $isConfirmingSubmit) {
            Button("交卷") { run.submit() }
            Button("继续作答", role: .cancel) {}
        }
        .confirmationDialog("离开模考？", isPresented: $isConfirmingLeave) {
            Button("保存并离开") { navigator.close() }
            Button("放弃这次模考", role: .destructive) {
                run.discard()
                navigator.close()
            }
            Button("继续考试", role: .cancel) {}
        } message: {
            Text("保存后可以在“历史”中从当前位置继续。")
        }
    }

    private var subtitle: String {
        if session.isReview {
            guard run.showsScore, let grade = session.grade else { return "查看解析" }
            return "答对 \(grade.correct) / \(grade.total)" + (run.band.map { "，估算 \($0.formatted(.number.precision(.fractionLength(1))))" } ?? "")
        }
        return "\(session.subject.partName) \(session.unit.part)，已答 \(session.answeredCount) / \(session.numbers.count)"
    }

    private var submitTitle: String {
        let missing = session.numbers.count - session.answeredCount
        return missing == 0 ? "确定交卷？" : "还有 \(missing) 题未作答，确定交卷？"
    }

    private var panes: some View {
        HSplitView {
            if let passage = session.unit.passage {
                PassageView(unit: session.unit, passage: passage, packID: run.packID)
                    .frame(minWidth: 320, idealWidth: 560, maxWidth: .infinity, maxHeight: .infinity)
            } else if session.isReview, let transcript = run.transcripts[session.unit.id] {
                TranscriptPane(run: run, transcript: transcript)
                    .frame(minWidth: 320, idealWidth: 460, maxWidth: .infinity, maxHeight: .infinity)
            }
            QuestionsPane(unit: session.unit)
                .frame(minWidth: 380, idealWidth: 620, maxWidth: .infinity, maxHeight: .infinity)
        }
        .id(session.unit.id)
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .navigation) {
            Button("返回", systemImage: "chevron.left") { if run.isLiveMock { isConfirmingLeave = true } else { navigator.close() } }
                .help("返回")
                .accessibilityIdentifier("close-activity")
        }
        ToolbarItemGroup {
            if !session.isReview { ClockLabel(session: session) }
            TextSizeMenu(size: $textSize)
            if session.isReview {
                if !session.isMock, run.showsScore {
                    Button("再做一遍", systemImage: "arrow.counterclockwise") {
                        // 上一次已交卷，关闭后重新打开就是新的作答。
                        navigator.close()
                        let id = session.unit.id
                        Task { navigator.open(.practice(unitID: id)) }
                    }
                    .help("再做一遍")
                }
                Button("解析", systemImage: "sidebar.trailing") { showsInspector.toggle() }.help("显示或隐藏解析")
            } else {
                Button("交卷") { isConfirmingSubmit = true }
                    .buttonStyle(.borderedProminent)
                    .keyboardShortcut(.return, modifiers: .command)
                    .accessibilityIdentifier("submit")
            }
        }
    }
}

private struct ClockLabel: View {
    let session: ExamSession

    var body: some View {
        let seconds = session.remaining ?? session.elapsed
        let isUrgent = session.remaining.map { $0 < 300 } ?? false
        Label(seconds.clock, systemImage: "clock")
            .labelStyle(.titleAndIcon)
            .monospacedDigit()
            .foregroundStyle(isUrgent ? .red : .secondary)
            .padding(.horizontal, 6)
            .accessibilityLabel(session.remaining == nil ? "已用时间" : "剩余时间")
            .accessibilityValue(seconds.clock)
    }
}

struct TextSizeMenu: View {
    static let range = 11.0...22.0
    @Binding var size: Double

    var body: some View {
        Menu {
            Button("放大") { size = min(Self.range.upperBound, size + 1) }.keyboardShortcut("+")
            Button("缩小") { size = max(Self.range.lowerBound, size - 1) }.keyboardShortcut("-")
            Button("默认大小") { size = 14 }.keyboardShortcut("0")
        } label: {
            Label("文字大小", systemImage: "textformat.size")
        }
        .help("文字大小")
    }
}

struct QuestionsPane: View {
    @Environment(ExamSession.self) private var session
    let unit: ExamUnit

    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: 32) {
                    if !unit.instructions.isEmpty { Text(unit.instructions.attributed).foregroundStyle(.secondary) }
                    ForEach(unit.groups) { QuestionGroupView(group: $0) }
                }
                .padding(24)
                .frame(maxWidth: 900, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
            .task(id: session.focusRequest) {
                guard let number = session.focusRequest.number, let target = scrollTarget(number) else { return }
                withAnimation { proxy.scrollTo(target, anchor: .center) }
            }
        }
        .background(.background)
        .accessibilityIdentifier("questions")
    }

    /// 多选题几个题号共用一处界面。
    private func scrollTarget(_ number: Int) -> Int? {
        guard let group = unit.groups.first(where: { $0.questions.contains { $0.number == number } }) else { return nil }
        if case .multiChoice = group.body { return group.questions[0].number }
        return number
    }
}

/// 底部题号条。模考时只展开当前 Part。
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
