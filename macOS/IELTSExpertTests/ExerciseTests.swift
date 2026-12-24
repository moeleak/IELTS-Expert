import AppKit
import IELTSCore
import SwiftUI
import Testing
@testable import IELTSExpert

/// When an exercise is saved and stopped.
@MainActor @Suite struct ExerciseTests {
    private final class Recorder: Exercise {
        var calls: [String] = []
        func pause() { calls.append("pause") }
        func resume() { calls.append("resume") }
        func close() { calls.append("close") }
    }

    private struct Screen: View {
        let navigator: Navigator
        let exercise: Recorder

        var body: some View {
            Group { if navigator.activity != nil { Color.clear.ending(exercise) } }.environment(navigator)
        }
    }

    private let navigator = Navigator()
    private let exercise = Recorder()
    private let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 300, height: 200), styleMask: [.titled], backing: .buffered, defer: false)

    private func open() async throws -> NSView {
        window.isReleasedWhenClosed = false
        navigator.open(.recall(unitId: "r1"))
        let view = NSHostingView(rootView: Screen(navigator: navigator, exercise: exercise))
        window.contentView = view
        window.orderFront(nil)
        try await wait { navigator.exercise === exercise }
        return view
    }

    private func wait(for condition: () -> Bool) async throws {
        for _ in 0..<100 where !condition() { try await Task.sleep(for: .milliseconds(50)) }
        #expect(condition(), "\(exercise.calls)")
    }

    @Test func leavingEndsIt() async throws {
        defer { window.close() }
        _ = try await open()
        navigator.close()
        try await wait { exercise.calls == ["close"] }
    }

    /// The settings can keep the app running without its main window.
    @Test func itGoesOnWhenItsWindowComesBack() async throws {
        defer { window.close() }
        let view = try await open()
        window.contentView = nil
        try await wait { exercise.calls == ["pause"] }
        window.contentView = view
        try await wait { exercise.calls == ["pause", "resume"] }
        navigator.close()
        try await wait { exercise.calls == ["pause", "resume", "close"] }
    }
}
