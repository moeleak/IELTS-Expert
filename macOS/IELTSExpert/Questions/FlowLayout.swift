import SwiftUI

/// Lays out text and fields in lines, wrapping like body text with aligned baselines.
nonisolated struct FlowLayout: Layout {
    nonisolated struct SpaceAfter: LayoutValueKey { static let defaultValue: CGFloat = 0 }
    nonisolated struct BreakAfter: LayoutValueKey { static let defaultValue = false }

    var lineSpacing: CGFloat = 6
    var alignment: HorizontalAlignment = .leading

    nonisolated private struct Line {
        var items: [(index: Int, x: CGFloat, size: CGSize, baseline: CGFloat)] = []
        var width: CGFloat = 0
        var ascent: CGFloat = 0
        var descent: CGFloat = 0
        var height: CGFloat { ascent + descent }
    }

    private func lines(_ subviews: Subviews, width: CGFloat) -> [Line] {
        var lines: [Line] = []
        var line = Line()
        var x: CGFloat = 0
        for (index, subview) in subviews.enumerated() {
            let proposal = ProposedViewSize(width: width.isFinite ? width : nil, height: nil)
            let ideal = subview.dimensions(in: .unspecified)
            let dimensions = ideal.width > width ? subview.dimensions(in: proposal) : ideal
            if x + dimensions.width > width, !line.items.isEmpty {
                lines.append(line)
                line = Line()
                x = 0
            }
            let baseline = dimensions[VerticalAlignment.firstTextBaseline]
            line.items.append((index, x, CGSize(width: dimensions.width, height: dimensions.height), baseline))
            line.ascent = max(line.ascent, baseline)
            line.descent = max(line.descent, dimensions.height - baseline)
            line.width = x + dimensions.width
            x = line.width + subview[SpaceAfter.self]
            if subview[BreakAfter.self] {
                lines.append(line)
                line = Line()
                x = 0
            }
        }
        if !line.items.isEmpty { lines.append(line) }
        return lines
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let lines = lines(subviews, width: proposal.width ?? .infinity)
        let height = lines.reduce(0) { $0 + $1.height } + lineSpacing * CGFloat(max(0, lines.count - 1))
        return CGSize(width: lines.map(\.width).max() ?? 0, height: height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var y = bounds.minY
        for line in lines(subviews, width: bounds.width) {
            let inset = alignment == .center ? (bounds.width - line.width) / 2 : 0
            for item in line.items {
                subviews[item.index].place(
                    at: CGPoint(x: bounds.minX + inset + item.x, y: y + line.ascent - item.baseline),
                    proposal: ProposedViewSize(item.size))
            }
            y += line.height + lineSpacing
        }
    }
}
