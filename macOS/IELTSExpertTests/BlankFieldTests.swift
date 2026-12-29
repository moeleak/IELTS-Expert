import AppKit
import IELTSCore
import SwiftUI
import Testing
@testable import IELTSExpert

@MainActor @Suite struct BlankFieldTests {
    private struct TableRow: View {
        @FocusState private var focus: Int?
        let changed: (Int?) -> Void

        var body: some View {
            ScrollView {
                HStack(alignment: .top) {
                    ForEach([8, 9, 10], id: \.self) { number in
                        TextField("", text: .constant(String(number)))
                            .textFieldStyle(.plain)
                            .focused($focus, equals: number)
                            .padding(.top, number == 9 ? 60 : 0)
                    }
                }
            }
            .modifier(BlankNavigation(focus: $focus, numbers: [8, 9, 10]))
            .onChange(of: focus) { changed(focus) }
            .task {
                try? await Task.sleep(for: .milliseconds(100))
                focus = 10
            }
        }
    }

    @Test func tabFollowsNumbersAcrossLines() async throws {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 640, height: 200), styleMask: .titled, backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        defer { window.close() }
        window.alphaValue = 0
        var current: Int?
        window.contentView = NSHostingView(rootView: TableRow { current = $0 })
        window.orderBack(nil)
        window.layoutIfNeeded()

        func checkCursor(_ number: Int) async throws {
            let answer = String(number)
            for _ in 0..<100 {
                if current == number, (window.firstResponder as? NSTextView)?.string == answer { return }
                try await Task.sleep(for: .milliseconds(10))
            }
            try #require(current == number)
            try #require((window.firstResponder as? NSTextView)?.string == answer)
        }
        try await checkCursor(10)
        for (number, backwards) in [(9, true), (8, true), (9, false), (10, false)] {
            let character = backwards ? "\u{19}" : "\t"
            let event = try #require(NSEvent.keyEvent(
                with: .keyDown, location: .zero, modifierFlags: backwards ? .shift : [],
                timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: window.windowNumber, context: nil,
                characters: character, charactersIgnoringModifiers: character, isARepeat: false, keyCode: 48))
            window.sendEvent(event)
            try await checkCursor(number)
        }
    }

    @Test func measuringTheIdealWidthDoesNotReplaceTheWrappedAnswer() throws {
        let engine = TextEngine()
        let view = AnnotatedTextView(engine: engine)
        engine.view = view
        let content = textContent(inlines: [.blank(number: 8)])
        let metrics = TextMetrics(isArial: false, points: 17, isBold: false, lineSpacing: 3, isCentered: false)
        let wrapped = CGRect(x: 0, y: -29, width: 135, height: 48)
        let single = CGRect(x: 0, y: -9, width: 207, height: 26)
        _ = engine.place(content, metrics: metrics, width: 156, boxes: [wrapped])
        view.frame.size = NSSize(width: 156, height: 90)
        view.show(.init(content: content, metrics: metrics, isSecondary: false, theme: nil, marks: [], evidence: nil))
        let attachment = try #require(view.textStorage?.attribute(.attachment, at: 0, effectiveRange: nil) as? BlankAttachment)
        _ = engine.place(content, metrics: metrics, width: 360, boxes: [single])
        engine.updateBlanks()
        #expect(attachment.box == wrapped)
        view.frame.size.width = 360
        #expect(attachment.box == single)
        view.frame.size.width = 156
        #expect(attachment.box == wrapped)
    }
}
