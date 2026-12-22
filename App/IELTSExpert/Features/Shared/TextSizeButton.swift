import SwiftUI

/// 工具栏的文字大小按钮，点开后用滑块调整。
struct TextSizeButton: View {
    @AppStorage(TextSize.key) private var size = TextSize.standard
    @State private var isPresented = false

    var body: some View {
        Button { isPresented.toggle() } label: {
            // 系统的 textformat.size 图标在中文环境会变成“大小”两个字，这里固定用一小一大两个字母。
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

/// 两端各有一个 A 的滑块，点 A 调整一档。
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
