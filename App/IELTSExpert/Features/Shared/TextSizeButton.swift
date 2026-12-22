import SwiftUI

/// The text size button in the toolbar; it opens a slider.
struct TextSizeButton: View {
    @AppStorage(TextSize.key) private var size = TextSize.standard
    @State private var isPresented = false

    var body: some View {
        Button { isPresented.toggle() } label: {
            // The system symbol textformat.size turns into Chinese characters in Chinese, so draw a small and a large letter instead.
            HStack(alignment: .firstTextBaseline, spacing: 1) {
                Text("A").font(.system(size: 11, weight: .semibold))
                Text("A").font(.system(size: 16, weight: .semibold))
            }
            .padding(.horizontal, 4)
        }
        .help("文字大小（⌘+ 放大，⌘− 缩小）")
        .accessibilityLabel("文字大小")
        .accessibilityIdentifier("text-size")
        .popover(isPresented: $isPresented, arrowEdge: .bottom) { panel }
    }

    private var panel: some View {
        VStack(spacing: 14) {
            HStack {
                Text("文字大小").font(.headline)
                Spacer()
                Text("\(Int(size))").font(.headline.monospacedDigit()).foregroundStyle(.secondary)
            }
            TextSizeSlider(size: $size)
            Button("恢复默认") { size = TextSize.standard }
                .buttonStyle(.link)
                .font(.callout)
                .disabled(size == TextSize.standard)
        }
        .padding(16)
        .frame(width: 260)
    }
}

/// A slider with an A at each end; click one to change by a step.
struct TextSizeSlider: View {
    @Binding var size: Double

    var body: some View {
        HStack(spacing: 10) {
            step("缩小", points: 12, offset: -1)
            Slider(value: Binding(get: { size }, set: { size = $0.rounded() }), in: TextSize.range) { Text("文字大小") }.labelsHidden()
            step("放大", points: 20, offset: 1)
        }
    }

    private func step(_ title: String, points: CGFloat, offset: Double) -> some View {
        Button { size = TextSize.stepped(size, by: offset) } label: {
            Text("A").font(.system(size: points, weight: .medium)).frame(width: 26, height: 26).contentShape(.rect)
        }
        .buttonStyle(.plain)
        .disabled(TextSize.stepped(size, by: offset) == size)
        .accessibilityLabel(title)
    }
}
