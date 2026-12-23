import SwiftUI

extension View {
    /// Let the table fill the detail pane throughout the animation. Giving it its final
    /// width on the first frame makes the columns jump and leaves a gap on the right.
    func slidesWithSidebar(_ sizing: SidebarTableSizing) -> some View {
        // Keep the scroll view from extending under the sidebar and changing its margins.
        padding(.leading, 1)
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .global) } action: { old, new in
                // A window resize moves the trailing edge. Only the sidebar moves the leading edge alone.
                let sliding = old.width > 0 && old.minX != new.minX && abs(old.maxX - new.maxX) < 1
                sizing.setSliding(sliding)
            }
    }
}

/// Fitting every column on every frame is expensive. While the sidebar moves, let
/// AppKit resize the first column and only touch the next one if it reaches its limit.
final class SidebarTableSizing {
    private weak var table: NSTableView?

    fileprivate func setSliding(_ sliding: Bool) {
        guard let table else { return }
        let style: NSTableView.ColumnAutoresizingStyle = sliding ? .reverseSequentialColumnAutoresizingStyle : .uniformColumnAutoresizingStyle
        if table.columnAutoresizingStyle != style { table.columnAutoresizingStyle = style }
    }

    /// A cell background can find its own table without searching the window's view hierarchy.
    var anchor: some View { Anchor(sizing: self) }

    private struct Anchor: NSViewRepresentable {
        let sizing: SidebarTableSizing

        func makeNSView(context: Context) -> Cell {
            let cell = Cell()
            cell.sizing = sizing
            return cell
        }

        func updateNSView(_ view: Cell, context: Context) {}

        final class Cell: NSView {
            weak var sizing: SidebarTableSizing?

            override func viewDidMoveToWindow() {
                super.viewDidMoveToWindow()
                guard window != nil, let table = enclosingScrollView?.documentView as? NSTableView else { return }
                sizing?.table = table
            }
        }
    }
}
