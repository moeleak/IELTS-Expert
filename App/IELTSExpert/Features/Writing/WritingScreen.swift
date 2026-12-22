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
        .navigationTitle(run.isMock ? Subject.writing.mockTitle : run.task.title)
        .task(id: run.isSubmitted) { await run.runClock() }
        .task(id: run.texts) {
            do { try await Task.sleep(for: .seconds(1)) } catch { return }
            run.save()
        }
        .onDisappear { run.save() }
        .sheet(isPresented: $isConfirmingLeave) {
            ConfirmationSheet.leaving(message: String(localized: "A writing mock exam can’t be continued later, so submit it before you leave."), confirmTitle: String(localized: "Submit and Leave")) {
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
            title: short.isEmpty ? String(localized: "You’ve reached the word count") : String(localized: "You’re below the word count"),
            message: String(localized: "Time used: \(run.elapsed.clock)"),
            progress: progress, progressText: progress.formatted(.percent.precision(.fractionLength(0))),
            confirmTitle: String(localized: "Done"), cancelTitle: String(localized: "Keep Writing"), onConfirm: { run.submit() }
        ) {
            VStack(spacing: 8) {
                ForEach(run.tasks.indices, id: \.self) { index in
                    LabeledContent("Task \(run.tasks[index].task)") {
                        Text("\(WordCounter.count(run.texts[index])) / \(run.tasks[index].minimumWords) words").monospacedDigit()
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
                Text("Spend about \(run.task.minutes) minutes and write at least \(run.task.minimumWords) words").font(.callout).foregroundStyle(.secondary)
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
                Picker("Task", selection: $run.index) {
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
                Text("\(run.wordCount) / \(run.task.minimumWords) words")
                    .monospacedDigit()
                    .foregroundStyle(run.wordCount >= run.task.minimumWords ? .green : .secondary)
                    .accessibilityIdentifier("word-count")
                Spacer()
                if run.isSubmitted {
                    Label("Saved to History. Time used: \(run.elapsed.clock)", systemImage: "checkmark.circle.fill").foregroundStyle(.green)
                    if !run.isMock {
                        Button("Revise This Version") { run.startNewDraft(keepingText: true) }
                        Button("Start Over") { run.startNewDraft(keepingText: false) }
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
            Button("Back", systemImage: "chevron.left", action: onExit)
                .help("Back")
                .accessibilityIdentifier("close-activity")
        }
        if !run.isSubmitted {
            ToolbarClock(clock: ClockLabel(seconds: run.remaining, isUrgent: run.remaining < 300, label: run.remaining < 0 ? String(localized: "Over time") : String(localized: "Time remaining")))
        }
        ToolbarItem { TextSizeButton() }
        if !run.isMock {
            ToolbarItem { Button("Previous Versions", systemImage: "clock.arrow.circlepath") { showsHistory.toggle() }.help("Previous Versions") }
        }
        ToolbarGap()
        if !run.isSubmitted {
            ToolbarItem(placement: .primaryAction) {
                SubmitButton(title: String(localized: "Done"), progress: progress) { isConfirmingSubmit = true }.disabled(run.texts.allSatisfy(\.isEmpty))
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
                    Text("\(WordCounter.count(essay.text)) words, time used: \(essay.elapsed.clock)").font(.caption).foregroundStyle(.secondary)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .contentShape(.rect)
            }
            .buttonStyle(.plain)
        }
        .overlay { if essays.isEmpty { ContentUnavailableView("No Previous Versions", systemImage: "doc.text", description: Text("Versions are saved here when you click Done.")) } }
        .sheet(item: $opened) { EssaySheet(essay: $0, title: String(localized: "Previous Versions")) }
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
                Text("\((essay.submittedAt ?? essay.updatedAt).formatted(date: .long, time: .shortened)), \(WordCounter.count(essay.text)) words, time used: \(essay.elapsed.clock)")
                    .font(.callout).foregroundStyle(.secondary)
            }
            .padding(16)
            Divider()
            ScrollView { Text(essay.text).lineSpacing(5).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading).padding(16) }
            Divider()
            HStack {
                Button("Copy All") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(essay.text, forType: .string)
                }
                Spacer()
                Button("Done") { dismiss() }.keyboardShortcut(.defaultAction)
            }
            .padding(16)
        }
        .frame(width: 620, height: 560)
    }
}
