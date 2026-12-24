import IELTSCore
import SwiftUI

/// A table layout with row and column spans, which `Grid` doesn't support for rows. The library decides the places and sizes.
nonisolated struct SpanTableLayout: Layout {
    nonisolated struct Placement: LayoutValueKey {
        static let defaultValue = CellPlacement(row: 0, column: 0, rowSpan: 1, columnSpan: 1)
    }

    let columns: Int
    let rows: Int
    var minimumColumnWidth: CGFloat = 44

    private func measure(_ subviews: Subviews, available: CGFloat) -> (widths: [Double], heights: [Double]) {
        var ideal = [Double](repeating: minimumColumnWidth, count: columns)
        for subview in subviews where subview[Placement.self].columnSpan == 1 {
            let column = subview[Placement.self].column
            ideal[column] = max(ideal[column], subview.sizeThatFits(.unspecified).width)
        }
        let widths = distributeWidths(ideal: ideal, available: available)
        let heights = rowHeights(rows: rows, cells: subviews.map { subview in
            let place = subview[Placement.self]
            let width = widths[place.column..<(place.column + place.columnSpan)].reduce(0, +)
            return CellHeight(place: place, height: subview.sizeThatFits(ProposedViewSize(width: width, height: nil)).height)
        })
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

struct BlockTableView<Blank: View>: View {
    @Environment(\.examTheme) private var theme
    let table: BlockTable
    let anchor: String
    let blank: (Int) -> Blank

    var body: some View {
        let grid = table.placement()
        let line = theme.map { AnyShapeStyle($0[\.text]) } ?? AnyShapeStyle(.separator)
        SpanTableLayout(columns: grid.columns, rows: table.rows.count) {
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
