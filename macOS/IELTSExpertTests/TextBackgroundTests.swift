import AppKit
import IELTSCore
import Testing
@testable import IELTSExpert

/// What is drawn behind selected and marked text.
@MainActor @Suite struct TextBackgroundTests {
    enum Kind: CaseIterable { case selection, highlight, note, evidence }

    /// Each line has letters that reach up and down.
    private static let text = Array(repeating: "gladly helped", count: 12).joined(separator: " ")
    /// From the first line into the third or a later one.
    private static let range = NSRange(location: 7, length: 125)
    private static let size = NSSize(width: 300, height: 300)

    private func makeText(_ kind: Kind? = nil, points: CGFloat = 16, isExam: Bool = true, text: String = Self.text, range: NSRange = Self.range, view: AnnotatedTextView = AnnotatedTextView()) -> AnnotatedTextView {
        view.frame = NSRect(origin: .zero, size: Self.size)
        view.appearance = NSAppearance(named: .aqua)
        let mark = AnnotationMark(id: 1, range: range, note: kind == .note ? "Note" : nil)
        view.show(.init(
            content: TextContent(text: text, parts: []),
            metrics: TextMetrics(isArial: isExam, points: points, isBold: false, lineSpacing: (points * 0.35).rounded(), isCentered: false),
            isSecondary: false, theme: isExam ? ExamTheme(contrast: .blackOnWhite, size: .regular) : nil,
            marks: kind == .highlight || kind == .note ? [mark] : [], evidence: kind == .evidence ? range : nil), boxes: [])
        if kind == .selection { view.setSelectedRange(range) }
        return view
    }

    // MARK: Pictures

    private struct Picture: Equatable {
        static let scale = 2
        let width: Int, height: Int
        var bytes: [UInt8]

        /// Draws on white, with two pixels per point as on most screens.
        init(size: NSSize, draw: (CGContext) -> Void) throws {
            width = Int(size.width) * Self.scale
            height = Int(size.height) * Self.scale
            bytes = [UInt8](repeating: 0, count: width * height * 4)
            let (width, height) = (width, height)
            try bytes.withUnsafeMutableBytes { data in
                let context = try #require(CGContext(
                    data: data.baseAddress, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4,
                    space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue))
                context.setFillColor(.white)
                context.fill(CGRect(x: 0, y: 0, width: width, height: height))
                context.scaleBy(x: CGFloat(Self.scale), y: CGFloat(Self.scale))
                draw(context)
            }
        }

        private func isDifferent(from other: Picture, _ x: Int, _ y: Int) -> Bool {
            let start = (y * width + x) * 4
            return (start..<start + 3).contains { abs(Int(bytes[$0]) - Int(other.bytes[$0])) > 24 }
        }

        /// The lines of pixels that differ, from top to bottom.
        func lines(besides other: Picture) -> [(rows: ClosedRange<Int>, columns: ClosedRange<Int>)] {
            var lines: [(rows: ClosedRange<Int>, columns: ClosedRange<Int>)] = []
            for y in 0..<height {
                let columns = (0..<width).filter { isDifferent(from: other, $0, y) }
                guard let first = columns.first, let last = columns.last else { continue }
                if let line = lines.last, line.rows.upperBound == y - 1 {
                    lines[lines.count - 1] = (line.rows.lowerBound...y, min(first, line.columns.lowerBound)...max(last, line.columns.upperBound))
                } else {
                    lines.append((y...y, first...last))
                }
            }
            return lines
        }
    }

    private func picture(of view: NSView) throws -> Picture {
        try Picture(size: view.bounds.size) { context in
            context.translateBy(x: 0, y: view.bounds.height)
            context.scaleBy(x: 1, y: -1)
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: true)
            view.draw(view.bounds)
            NSGraphicsContext.restoreGraphicsState()
        }
    }

    // MARK: Size

    @Test(arguments: Kind.allCases, [16, 17.6, 19, 22]) func isAsTallAsTheLettersInTheExamStyle(kind: Kind, points: CGFloat) throws {
        try assertFits(kind, points: points, isExam: true)
    }

    // The line below a note is another colour that belongs to it.
    @Test(arguments: [Kind.selection, .highlight, .evidence], [13, 15, 18]) func isAsTallAsTheLetters(kind: Kind, points: CGFloat) throws {
        try assertFits(kind, points: points, isExam: false)
    }

    private func assertFits(_ kind: Kind, points: CGFloat, isExam: Bool) throws {
        let empty = try Picture(size: Self.size) { _ in }
        let plain = try picture(of: makeText(points: points, isExam: isExam))
        let letters = plain.lines(besides: empty)
        let background = try picture(of: makeText(kind, points: points, isExam: isExam)).lines(besides: plain)
        try #require(letters.count > 3)
        try #require(background.count >= 3, "the lines aren't apart: \(background)")
        // One point more on each side, and at most a pixel because of rounding.
        for (line, text) in zip(background, letters) {
            #expect((1...3).contains(text.rows.lowerBound - line.rows.lowerBound), "top \(line), text \(text)")
            #expect((1...3).contains(line.rows.upperBound - text.rows.upperBound), "bottom \(line), text \(text)")
            #expect(line.columns.upperBound - text.columns.upperBound <= 3, "right \(line), text \(text)")
        }
        #expect(Set(background.map(\.rows.count)).count == 1, "\(background)")
        // Lines between the first and the last are covered as a whole.
        for (line, text) in zip(background, letters).dropFirst().prefix(background.count - 2) {
            #expect(abs(line.columns.lowerBound - text.columns.lowerBound) <= 3 && abs(line.columns.upperBound - text.columns.upperBound) <= 3, "\(line), text \(text)")
        }
    }

    /// The letters are white on a white page, so an accent outside of the background couldn't be seen.
    @Test func capitalsWithAccentsAreCovered() throws {
        let text = "gladly\nÉcole gladly"
        let all = NSRange(location: 0, length: (text as NSString).length)
        let empty = try Picture(size: Self.size) { _ in }
        let plain = try picture(of: makeText(text: text))
        let letters = try #require(plain.lines(besides: empty).last)
        let background = try #require(try picture(of: makeText(.selection, text: text, range: all)).lines(besides: plain).last)
        #expect(background.rows.lowerBound < letters.rows.lowerBound)
        #expect(background.rows.upperBound > letters.rows.upperBound)
    }

    // MARK: Changes

    private func makeWindow() -> NSWindow {
        let window = NSWindow(contentRect: NSRect(origin: NSPoint(x: 100, y: 100), size: Self.size), styleMask: .borderless, backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        return window
    }

    /// Remembers what was drawn.
    private final class RecordingTextView: AnnotatedTextView {
        var drawn = CGRect.null

        override func draw(_ dirtyRect: NSRect) {
            drawn = drawn.union(dirtyRect)
            super.draw(dirtyRect)
        }
    }

    /// Thin lines of a longer selection stayed at the edges of the part that was drawn again, on screens with two pixels per point.
    @Test func anotherSelectionDrawsTheWholeTextAgain() {
        let window = makeWindow()
        defer { window.close() }
        let container = NSView(frame: NSRect(origin: .zero, size: Self.size))
        container.wantsLayer = true
        let view = RecordingTextView()
        _ = makeText(view: view)
        container.addSubview(view)
        window.contentView = container
        window.orderFront(nil)
        for length in [90, 30] {
            view.drawn = .null
            view.setSelectedRange(NSRange(location: 7, length: length))
            window.displayIfNeeded()
            CATransaction.flush()
            #expect(view.drawn.contains(view.bounds), "\(view.drawn) of \(view.bounds), length \(length)")
        }
    }

    /// Selecting backwards again must look like a selection that was never longer, also when the lines don't begin at whole points.
    @Test(arguments: [0, 0.25, 0.5, 0.75]) func aSmallerSelectionLeavesNothingBehind(offset: CGFloat) throws {
        func shown(_ lengths: [Int]) throws -> Picture {
            let window = makeWindow()
            defer { window.close() }
            let container = NSView(frame: NSRect(origin: .zero, size: Self.size))
            container.wantsLayer = true
            let view = makeText()
            view.frame.origin = NSPoint(x: 0, y: offset)
            container.addSubview(view)
            window.contentView = container
            window.orderFront(nil)
            for length in lengths {
                view.setSelectedRange(NSRange(location: 7, length: length))
                window.displayIfNeeded()
                CATransaction.flush()
            }
            let layer = try #require(container.layer)
            return try Picture(size: Self.size) { layer.render(in: $0) }
        }
        let short = try shown([30])
        #expect(try shown([90]) != short, "nothing is drawn")
        let left = try shown([90, 70, 62, 45, 30]).lines(besides: short)
        #expect(left.isEmpty, "\(left)")
    }
}
