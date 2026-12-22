import AppKit
import IELTSPackKit
import SwiftData
import SwiftUI

/// A writing practice or mock exam. Writing uses the exam or native appearance according to the settings; a finished essay is always native.
struct WritingScreen: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage(ExamAppearance.key) private var appearance = ExamAppearance.computer
    @State private var isConfirmingLeave = false
    @State var run: WritingRun

    var body: some View {
        Group {
            if appearance == .computer, !run.isSubmitted {
                ComputerWritingView(run: run, onExit: leave)
            } else {
                NativeWritingView(run: run, onExit: leave)
            }
        }
        .navigationTitle(run.isMock ? "写作模考" : run.task.title)
        .task(id: run.isSubmitted) { await run.runClock() }
        .task(id: run.texts) {
            do { try await Task.sleep(for: .seconds(1)) } catch { return }
            run.save()
        }
        .onDisappear { run.save() }
        .sheet(isPresented: $isConfirmingLeave) {
            ConfirmationSheet.leaving(message: "写作模考不能中途继续，离开前需要先交卷。", confirmTitle: "交卷并离开") {
                run.submit()
                navigator.close()
            } onDiscard: {
                run.discard()
                navigator.close()
            }
        }
    }

    private func leave() {
        if run.isMock, !run.isSubmitted { isConfirmingLeave = true } else { navigator.close() }
    }
}

private struct NativeWritingView: View {
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    @State private var showsHistory = false
    @State private var isConfirmingSubmit = false
    @Bindable var run: WritingRun
    let onExit: () -> Void

    var body: some View {
        HSplitView {
            prompt.annotatable(unitID: run.task.id, packID: run.packID).frame(minWidth: 320, idealWidth: 520, maxWidth: .infinity, maxHeight: .infinity)
            editor.frame(minWidth: 380, idealWidth: 640, maxWidth: .infinity, maxHeight: .infinity)
        }
        .font(.system(size: textSize))
        .inspector(isPresented: $showsHistory) {
            EssayHistory(unitID: run.task.id).inspectorColumnWidth(min: 240, ideal: 280, max: 400)
        }
        .navigationSubtitle(run.isMock ? "Task \(run.task.task)" : run.task.titleZh ?? "Task \(run.task.task)")
        .toolbar { toolbar }
        .sheet(isPresented: $isConfirmingSubmit) { submitSheet }
    }

    private var submitSheet: some View {
        let short = run.tasks.indices.filter { WordCounter.count(run.texts[$0]) < run.tasks[$0].minimumWords }
        return ConfirmationSheet(
            title: short.isEmpty ? "字数已达到要求" : "字数还不够",
            message: "用时 \(run.elapsed.clock)",
            progress: progress, progressText: progress.formatted(.percent.precision(.fractionLength(0))),
            confirmTitle: "完成", cancelTitle: "继续写", onConfirm: { run.submit() }
        ) {
            VStack(spacing: 8) {
                ForEach(run.tasks.indices, id: \.self) { index in
                    LabeledContent("Task \(run.tasks[index].task)") {
                        Text("\(WordCounter.count(run.texts[index])) / \(run.tasks[index].minimumWords) 词").monospacedDigit()
                    }
                }
            }
        }
    }

    /// The average completion of the word counts.
    private var progress: Double {
        run.tasks.indices.map { min(1, Double(WordCounter.count(run.texts[$0])) / Double(max(1, run.tasks[$0].minimumWords))) }.reduce(0, +) / Double(max(1, run.tasks.count))
    }

    private var prompt: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Text("建议用时 \(run.task.minutes) 分钟，不少于 \(run.task.minimumWords) 词").font(.callout).foregroundStyle(.secondary)
                ForEach(Array(run.task.prompt.enumerated()), id: \.offset) { AnnotatedText($0.element, anchor: "prompt/\($0.offset)") }
                if let image = run.task.image { PackImage(path: image).id(image) }
            }
            .padding(24)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .background(.background)
    }

    private var editor: some View {
        VStack(spacing: 0) {
            if run.isMock {
                Picker("任务", selection: $run.index) {
                    ForEach(run.tasks.indices, id: \.self) { Text("Task \(run.tasks[$0].task)").tag($0) }
                }
                .pickerStyle(.segmented).labelsHidden().fixedSize().padding(10)
                Divider()
            }
            TextEditor(text: $run.texts[run.index])
                .lineSpacing(textSize * 0.35)
                .scrollContentBackground(.hidden)
                .autocorrectionDisabled()
                .disabled(run.isSubmitted)
                .padding(20)
                .accessibilityIdentifier("essay")
            Divider()
            HStack {
                Text("\(run.wordCount) / \(run.task.minimumWords) 词")
                    .monospacedDigit()
                    .foregroundStyle(run.wordCount >= run.task.minimumWords ? .green : .secondary)
                    .accessibilityIdentifier("word-count")
                Spacer()
                if run.isSubmitted {
                    Label("已保存到历史，用时 \(run.elapsed.clock)", systemImage: "checkmark.circle.fill").foregroundStyle(.green)
                    if !run.isMock {
                        Button("在此基础上修改") { run.startNewDraft(keepingText: true) }
                        Button("重新写") { run.startNewDraft(keepingText: false) }
                    }
                }
            }
            .font(.body)
            .padding(.horizontal, 16)
            .padding(.vertical, 10)
            .background(.bar)
        }
        .background(.background)
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .navigation) {
            Button("返回", systemImage: "chevron.left", action: onExit)
                .help("返回")
                .accessibilityIdentifier("close-activity")
        }
        if !run.isSubmitted {
            ToolbarClock(clock: ClockLabel(seconds: run.remaining, isUrgent: run.remaining < 300, label: run.remaining < 0 ? "已超时" : "剩余时间"))
        }
        ToolbarItem { TextSizeButton() }
        if !run.isMock {
            ToolbarItem { Button("历史版本", systemImage: "clock.arrow.circlepath") { showsHistory.toggle() }.help("历史版本") }
        }
        ToolbarGap()
        if !run.isSubmitted {
            ToolbarItem(placement: .primaryAction) {
                SubmitButton(title: "完成", progress: progress) { isConfirmingSubmit = true }.disabled(run.texts.allSatisfy(\.isEmpty))
            }
        }
    }
}

private struct EssayHistory: View {
    @Query private var essays: [Essay]
    @State private var opened: Essay?

    init(unitID: String) {
        _essays = Query(filter: #Predicate { $0.unitID == unitID && $0.submittedAt != nil }, sort: \.updatedAt, order: .reverse)
    }

    var body: some View {
        List(essays) { essay in
            Button { opened = essay } label: {
                VStack(alignment: .leading, spacing: 2) {
                    Text((essay.submittedAt ?? essay.updatedAt).formatted(date: .abbreviated, time: .shortened))
                    Text("\(WordCounter.count(essay.text)) 词，用时 \(essay.elapsed.clock)").font(.caption).foregroundStyle(.secondary)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .contentShape(.rect)
            }
            .buttonStyle(.plain)
        }
        .overlay { if essays.isEmpty { ContentUnavailableView("没有历史版本", systemImage: "doc.text", description: Text("点“完成”后会保存在这里。")) } }
        .sheet(item: $opened) { EssaySheet(essay: $0, title: "历史版本") }
    }
}

struct EssaySheet: View {
    @Environment(\.dismiss) private var dismiss
    let essay: Essay
    let title: String

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            VStack(alignment: .leading, spacing: 4) {
                Text(title).font(.headline)
                Text("\((essay.submittedAt ?? essay.updatedAt).formatted(date: .long, time: .shortened))，\(WordCounter.count(essay.text)) 词，用时 \(essay.elapsed.clock)")
                    .font(.callout).foregroundStyle(.secondary)
            }
            .padding(16)
            Divider()
            ScrollView { Text(essay.text).lineSpacing(5).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading).padding(16) }
            Divider()
            HStack {
                Button("拷贝全文") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(essay.text, forType: .string)
                }
                Spacer()
                Button("完成") { dismiss() }.keyboardShortcut(.defaultAction)
            }
            .padding(16)
        }
        .frame(width: 620, height: 560)
    }
}
