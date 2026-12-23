import IELTSPackKit
import SwiftUI

/// A table layout with row and column spans. `Grid` doesn't support row spans, so this computes them.
nonisolated struct SpanTableLayout: Layout {
    nonisolated struct Placement: LayoutValueKey, Equatable {
        static let defaultValue = Placement(row: 0, column: 0, rowSpan: 1, columnSpan: 1)
        var row: Int
        var column: Int
        var rowSpan: Int
        var columnSpan: Int
    }

    let columns: Int
    let rows: Int
    var minimumColumnWidth: CGFloat = 44

    /// Fills the next free cell, following the same rules as HTML.
    static func placements(for rows: [[Block.Cell]]) -> (cells: [[Placement]], columns: Int, rows: Int) {
        var occupied: Set<SIMD2<Int>> = []
        var columns = 0
        let cells = rows.enumerated().map { row, cells in
            var column = 0
            return cells.map { cell -> Placement in
                while occupied.contains(SIMD2(row, column)) { column += 1 }
                let rowSpan = min(cell.rowSpan, rows.count - row)
                for r in row..<(row + rowSpan) { for c in column..<(column + cell.columnSpan) { occupied.insert(SIMD2(r, c)) } }
                defer { column += cell.columnSpan }
                columns = max(columns, column + cell.columnSpan)
                return Placement(row: row, column: column, rowSpan: rowSpan, columnSpan: cell.columnSpan)
            }
        }
        return (cells, columns, rows.count)
    }

    /// Narrow columns keep their ideal width; the others share what is left.
    static func distribute(_ ideal: [CGFloat], available: CGFloat) -> [CGFloat] {
        guard ideal.reduce(0, +) > available else { return ideal }
        var widths = ideal
        var open = Set(ideal.indices)
        var space = available
        while !open.isEmpty {
            let share = space / CGFloat(open.count)
            let fitting = open.filter { ideal[$0] <= share }
            if fitting.isEmpty {
                for column in open { widths[column] = max(0, share) }
                break
            }
            for column in fitting { space -= ideal[column] }
            open.subtract(fitting)
        }
        return widths
    }

    private func measure(_ subviews: Subviews, available: CGFloat) -> (widths: [CGFloat], heights: [CGFloat]) {
        var ideal = [CGFloat](repeating: minimumColumnWidth, count: columns)
        for subview in subviews where subview[Placement.self].columnSpan == 1 {
            let column = subview[Placement.self].column
            ideal[column] = max(ideal[column], subview.sizeThatFits(.unspecified).width)
        }
        let widths = Self.distribute(ideal, available: available)
        var heights = [CGFloat](repeating: 0, count: rows)
        for spanning in [false, true] {
            for subview in subviews {
                let place = subview[Placement.self]
                guard (place.rowSpan > 1) == spanning else { continue }
                let width = widths[place.column..<(place.column + place.columnSpan)].reduce(0, +)
                let height = subview.sizeThatFits(ProposedViewSize(width: width, height: nil)).height
                let range = place.row..<(place.row + place.rowSpan)
                let missing = height - heights[range].reduce(0, +)
                if missing > 0 { heights[range.upperBound - 1] += missing }
            }
        }
        return (widths, heights)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let (widths, heights) = measure(subviews, available: proposal.width ?? .infinity)
        return CGSize(width: widths.reduce(0, +), height: heights.reduce(0, +))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let (widths, heights) = measure(subviews, available: bounds.width)
        for subview in subviews {
            let place = subview[Placement.self]
            subview.place(
                at: CGPoint(x: bounds.minX + widths[..<place.column].reduce(0, +), y: bounds.minY + heights[..<place.row].reduce(0, +)),
                proposal: ProposedViewSize(
                    width: widths[place.column..<(place.column + place.columnSpan)].reduce(0, +),
                    height: heights[place.row..<(place.row + place.rowSpan)].reduce(0, +)))
        }
    }
}

struct BlockTable<Blank: View>: View {
    @Environment(\.examTheme) private var theme
    let table: Block.Table
    let anchor: String
    let blank: (Int) -> Blank

    var body: some View {
        let grid = SpanTableLayout.placements(for: table.rows)
        let line = theme.map { AnyShapeStyle($0[\.text]) } ?? AnyShapeStyle(.separator)
        SpanTableLayout(columns: grid.columns, rows: grid.rows) {
            ForEach(Array(table.rows.enumerated()), id: \.offset) { row, cells in
                ForEach(Array(cells.enumerated()), id: \.offset) { column, cell in
                    BlocksView(blocks: cell.blocks, anchor: "\(anchor)/\(row).\(column)", isBold: cell.isHeader && theme != nil, blank: blank)
                        .padding(8)
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                        .background(cell.isHeader && theme == nil ? AnyShapeStyle(.quaternary.opacity(0.5)) : AnyShapeStyle(.clear))
                        .overlay { if table.bordered { Rectangle().strokeBorder(line, lineWidth: 0.5) } }
                        .layoutValue(key: SpanTableLayout.Placement.self, value: grid.cells[row][column])
                }
            }
        }
        .overlay { if table.bordered { Rectangle().strokeBorder(line, lineWidth: 0.5) } }
    }
}
