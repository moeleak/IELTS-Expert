import SwiftUI

extension View {
    /// Shows a resizable panel at the right side.
    ///
    /// The system's `inspector` keeps the main area as wide as it was before the panel opened, so both together reach over the edges of the window.
    func sidePanel(isPresented: Bool, @ViewBuilder content: @escaping () -> some View) -> some View {
        modifier(SidePanel(isPresented: isPresented, panel: content))
    }
}

private struct SidePanel<Panel: View>: ViewModifier {
    /// The panes beside the panel need this much, see `SplitPane`.
    private static var mainWidth: Double { SplitPane.leading.narrow + SplitPane.trailing.narrow + 2 }

    @AppStorage("SidePanelWidth") private var width = 320.0
    @State private var available = 1280.0
    @State private var widthBeforeDrag: Double?
    let isPresented: Bool
    @ViewBuilder let panel: () -> Panel

    private var limits: ClosedRange<Double> { 240...max(240, min(480, available - Self.mainWidth)) }
    private var shownWidth: Double { min(max(width, limits.lowerBound), limits.upperBound) }

    func body(content: Content) -> some View {
        HStack(spacing: 0) {
            content
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .environment(\.isBesidePanel, isPresented)
            if isPresented {
                HStack(spacing: 0) {
                    Divider()
                    panel().frame(width: shownWidth).frame(maxHeight: .infinity)
                }
                .background(Color(nsColor: .windowBackgroundColor))
                .overlay(alignment: .leading) { handle }
                .transition(.move(edge: .trailing))
            }
        }
        .animation(.snappy(duration: 0.25), value: isPresented)
        // Measures the space that is there, even while a wide panel does not fit into a window that got smaller.
        .frame(minWidth: 0, maxWidth: .infinity)
        .onGeometryChange(for: Double.self) { $0.size.width } action: { available = $0 }
    }

    private var handle: some View {
        Color.clear
            .frame(width: 8)
            .contentShape(.rect)
            .offset(x: -4)
            .pointerStyle(.columnResize)
            .gesture(
                DragGesture(minimumDistance: 1, coordinateSpace: .global)
                    .onChanged { drag in
                        let start = widthBeforeDrag ?? shownWidth
                        widthBeforeDrag = start
                        width = min(max(start - Double(drag.translation.width), limits.lowerBound), limits.upperBound)
                    }
                    .onEnded { _ in widthBeforeDrag = nil })
            .accessibilityHidden(true)
    }
}

/// Panes may become narrower while a panel is open next to them.
private struct BesidePanelKey: EnvironmentKey {
    static let defaultValue = false
}

extension EnvironmentValues {
    fileprivate var isBesidePanel: Bool {
        get { self[BesidePanelKey.self] }
        set { self[BesidePanelKey.self] = newValue }
    }
}

/// The width of a pane in a split view.
struct SplitPane: ViewModifier {
    @Environment(\.isBesidePanel) private var isBesidePanel
    let minimum: Double
    let narrow: Double
    let ideal: Double

    static let leading = SplitPane(minimum: 320, narrow: 270, ideal: 540)
    static let trailing = SplitPane(minimum: 380, narrow: 300, ideal: 630)

    func body(content: Content) -> some View {
        content.frame(minWidth: isBesidePanel ? narrow : minimum, idealWidth: ideal, maxWidth: .infinity, maxHeight: .infinity)
    }
}
