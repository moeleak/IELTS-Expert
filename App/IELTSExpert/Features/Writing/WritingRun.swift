import Foundation
import IELTSPackKit
import Observation

/// 一篇练习或一套 Task 1 + 2 模考。
@Observable
final class WritingRun {
    let tasks: [WritingTask]
    let isMock: Bool
    let limit: TimeInterval

    var index = 0
    var texts: [String]
    private(set) var elapsed: TimeInterval = 0
    private(set) var isSubmitted = false

    @ObservationIgnored private var essays: [Essay?]
    @ObservationIgnored private var isDiscarded = false
    @ObservationIgnored private let store: RecordStore

    init(tasks: [WritingTask], isMock: Bool, store: RecordStore) {
        self.tasks = tasks
        self.isMock = isMock
        self.store = store
        limit = TimeInterval((isMock ? MockPaper.minutes : tasks[0].minutes) * 60)
        essays = tasks.map { isMock ? nil : store.draft(unitID: $0.id) }
        texts = essays.map { $0?.text ?? "" }
        elapsed = essays.compactMap { $0?.elapsed }.max() ?? 0
    }

    var packID: String { store.packID }
    var task: WritingTask { tasks[index] }
    var wordCount: Int { WordCounter.count(texts[index]) }
    /// 练习可以超时继续写，此时为负。
    var remaining: TimeInterval { limit - elapsed }

    func runClock() async {
        let clock = SuspendingClock()
        var last = clock.now
        while !Task.isCancelled, !isSubmitted {
            do { try await Task.sleep(for: .seconds(1), clock: clock) } catch { return }
            let now = clock.now
            elapsed += (now - last) / .seconds(1)
            last = now
            if isMock, elapsed >= limit { submit() }
        }
    }

    func save() {
        guard !isSubmitted, !isDiscarded else { return }
        for index in tasks.indices {
            if essays[index] == nil, texts[index].isEmpty { continue }
            let essay = essays[index] ?? Essay(packID: store.packID, unitID: tasks[index].id, isMock: isMock)
            if essays[index] == nil { store.context.insert(essay) }
            essays[index] = essay
            guard essay.text != texts[index] || essay.elapsed != elapsed else { continue }
            essay.text = texts[index]
            essay.elapsed = elapsed
            essay.updatedAt = .now
        }
        store.save()
    }

    func submit() {
        guard !isSubmitted else { return }
        save()
        for essay in essays { essay?.submittedAt = .now }
        store.save()
        isSubmitted = true
    }

    /// 在已完成的版本上另起一稿，旧版本保留在历史中。
    func startNewDraft(keepingText: Bool) {
        essays = tasks.map { _ in nil }
        if !keepingText { texts = tasks.map { _ in "" } }
        elapsed = 0
        isSubmitted = false
    }

    func discard() {
        for case let essay? in essays { store.context.delete(essay) }
        store.save()
        isDiscarded = true
    }
}
