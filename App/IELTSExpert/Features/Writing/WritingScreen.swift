import AppKit
import IELTSPackKit
import SwiftData
import SwiftUI

struct WritingScreen: View {
    @Environment(Navigator.self) private var navigator
    @AppStorage("TextSize") private var textSize = 14.0
    @State private var showsHistory = false
    @State private var isConfirmingLeave = false
    @State private var isConfirmingSubmit = false
    @State var run: WritingRun

    var body: some View {
        HSplitView {
            prompt.frame(minWidth: 320, idealWidth: 520, maxWidth: .infinity, maxHeight: .infinity)
            editor.frame(minWidth: 380, idealWidth: 640, maxWidth: .infinity, maxHeight: .infinity)
        }
        .font(.system(size: textSize))
        .inspector(isPresented: $showsHistory) {
            EssayHistory(unitID: run.task.id).inspectorColumnWidth(min: 240, ideal: 280, max: 400)
        }
        .navigationTitle(run.isMock ? "写作模考" : run.task.title)
        .navigationSubtitle(run.isMock ? "Task \(run.task.task)" : run.task.titleZh ?? "Task \(run.task.task)")
        .toolbar { toolbar }
        .task(id: run.isSubmitted) { await run.runClock() }
        .task(id: run.texts) {
            do { try await Task.sleep(for: .seconds(1)) } catch { return }
            run.save()
        }
        .onDisappear { run.save() }
        .confirmationDialog("离开模考？", isPresented: $isConfirmingLeave) {
            Button("交卷并离开") {
                run.submit()
                navigator.close()
            }
            Button("放弃这次模考", role: .destructive) {
                run.discard()
                navigator.close()
            }
            Button("继续考试", role: .cancel) {}
        }
        .confirmationDialog("确定完成？", isPresented: $isConfirmingSubmit) {
            Button("完成") { run.submit() }
            Button("继续写", role: .cancel) {}
        } message: {
            let short = run.tasks.indices.filter { WordCounter.count(run.texts[$0]) < run.tasks[$0].minimumWords }
            if !short.isEmpty { Text(short.map { "Task \(run.tasks[$0].task) 不足 \(run.tasks[$0].minimumWords) 词" }.joined(separator: "，")) }
        }
    }

    private var prompt: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Text("建议用时 \(run.task.minutes) 分钟，不少于 \(run.task.minimumWords) 词").font(.callout).foregroundStyle(.secondary)
                ForEach(Array(run.task.prompt.enumerated()), id: \.offset) { Text($0.element).textSelection(.enabled) }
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
            Button("返回", systemImage: "chevron.left") { if run.isMock, !run.isSubmitted { isConfirmingLeave = true } else { navigator.close() } }
                .accessibilityIdentifier("close-activity")
        }
        ToolbarItemGroup {
            if !run.isSubmitted {
                let isOver = run.remaining < 0
                Label((isOver ? "+" : "") + abs(run.remaining).clock, systemImage: "clock")
                    .labelStyle(.titleAndIcon).monospacedDigit()
                    .foregroundStyle(run.remaining < 300 ? .red : .secondary)
                    .padding(.horizontal, 6)
                    .accessibilityLabel(isOver ? "已超时" : "剩余时间")
            }
            TextSizeMenu(size: $textSize)
            if !run.isMock { Button("历史版本", systemImage: "clock.arrow.circlepath") { showsHistory.toggle() }.help("历史版本") }
            if !run.isSubmitted {
                Button("完成") { isConfirmingSubmit = true }
                    .buttonStyle(.borderedProminent)
                    .disabled(run.texts.allSatisfy(\.isEmpty))
                    .accessibilityIdentifier("submit")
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
