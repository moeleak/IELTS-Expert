import SwiftUI

/// 进度圆环，用前景色绘制。
struct ProgressRing: View {
    let value: Double
    var lineWidth: CGFloat = 2.5

    var body: some View {
        ZStack {
            Circle().stroke(.primary.opacity(0.22), lineWidth: lineWidth)
            Circle().trim(from: 0, to: min(max(0, value), 1)).stroke(style: StrokeStyle(lineWidth: lineWidth, lineCap: .round)).rotationEffect(.degrees(-90))
        }
        .padding(lineWidth / 2)
        .accessibilityHidden(true)
    }
}

/// 工具栏的交卷按钮。圆环显示完成进度，全部完成后变成对勾。
struct SubmitButton: View {
    let title: String
    let progress: Double
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 7) {
                if progress >= 1 {
                    Image(systemName: "checkmark").font(.system(size: 11, weight: .bold)).frame(width: 14, height: 14)
                } else {
                    ProgressRing(value: progress).frame(width: 14, height: 14)
                }
                Text(title).fontWeight(.medium)
            }
            .padding(.horizontal, 6)
        }
        .buttonStyle(.borderedProminent)
        .keyboardShortcut(.return, modifiers: .command)
        .help("\(title)（⌘↩）")
        .accessibilityLabel(title)
        .accessibilityIdentifier("submit")
    }
}

/// 交卷、离开模考等操作前的确认面板。
struct ConfirmationSheet<Details: View>: View {
    @Environment(\.dismiss) private var dismiss
    let title: String
    let message: String
    /// 有值时在顶部显示圆环，圆环中间为 `progressText`。
    var progress: Double?
    var progressText = ""
    let confirmTitle: String
    let cancelTitle: String
    var destructive: (title: String, action: () -> Void)?
    let onConfirm: () -> Void
    @ViewBuilder let details: Details

    var body: some View {
        VStack(spacing: 18) {
            if let progress {
                ProgressRing(value: progress, lineWidth: 7)
                    .foregroundStyle(progress >= 1 ? AnyShapeStyle(.green) : AnyShapeStyle(.tint))
                    .frame(width: 92, height: 92)
                    .overlay { Text(progressText).font(.title3.bold().monospacedDigit()) }
                    .padding(.top, 4)
            }
            VStack(spacing: 5) {
                Text(title).font(.title3.bold())
                Text(message).font(.callout).foregroundStyle(.secondary)
            }
            .multilineTextAlignment(.center)
            details
            VStack(spacing: 10) {
                HStack(spacing: 10) {
                    Button { dismiss() } label: { Text(cancelTitle).frame(maxWidth: .infinity) }.keyboardShortcut(.cancelAction)
                    Button { finish(onConfirm) } label: { Text(confirmTitle).frame(maxWidth: .infinity) }
                        .buttonStyle(.borderedProminent)
                        .keyboardShortcut(.defaultAction)
                        .accessibilityIdentifier("confirm-submit")
                }
                .controlSize(.large)
                if let destructive {
                    Button(destructive.title, role: .destructive) { finish(destructive.action) }.buttonStyle(.plain).font(.callout).foregroundStyle(.red)
                }
            }
        }
        .padding(24)
        .frame(width: 360)
    }

    private func finish(_ action: () -> Void) {
        dismiss()
        action()
    }
}

extension ConfirmationSheet where Details == EmptyView {
    /// 离开模考前的确认。
    static func leaving(message: String, confirmTitle: String, onConfirm: @escaping () -> Void, onDiscard: @escaping () -> Void) -> Self {
        ConfirmationSheet(title: "离开模考？", message: message, confirmTitle: confirmTitle, cancelTitle: "继续考试", destructive: ("放弃这次模考", onDiscard), onConfirm: onConfirm) { EmptyView() }
    }
}

/// 工具栏中的计时。只是信息，不画成按钮的样子。
struct ClockLabel: View {
    let seconds: TimeInterval
    let isUrgent: Bool
    let label: String

    var body: some View {
        HStack(spacing: 5) {
            Image(systemName: "clock").font(.system(size: 12))
            Text(seconds < 0 ? "+\(abs(seconds).clock)" : seconds.clock).font(.body.monospacedDigit())
        }
        .foregroundStyle(isUrgent ? AnyShapeStyle(.red) : AnyShapeStyle(.secondary))
        .fixedSize()
        .padding(.horizontal, 4)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(label)
        .accessibilityValue(abs(seconds).clock)
    }
}

/// macOS 26 会把相邻的工具栏按钮合进同一块玻璃，用它隔开。
struct ToolbarGap: ToolbarContent {
    var body: some ToolbarContent {
        if #available(macOS 26, *) { ToolbarSpacer(.fixed) }
    }
}

struct ToolbarClock: ToolbarContent {
    let clock: ClockLabel

    var body: some ToolbarContent {
        if #available(macOS 26, *) {
            ToolbarItem { clock }.sharedBackgroundVisibility(.hidden)
        } else {
            ToolbarItem { clock }
        }
    }
}
