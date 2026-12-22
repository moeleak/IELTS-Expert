import SwiftUI

/// The full-page options opened from the top-right menu: submission page, contrast, text size and exit.
struct ExamOptions: View {
    private enum Page: String { case options = "Options", contrast = "Contrast", textSize = "Text size" }

    @Environment(\.examTheme) private var theme
    @State private var page = Page.options
    @Binding var isPresented: Bool
    @Binding var textSize: ExamTextSize
    @Binding var contrast: ExamContrast
    let onSubmissionPage: () -> Void
    let onExit: () -> Void

    var body: some View {
        if let theme {
            VStack(spacing: 24) {
                ZStack {
                    Text(page.rawValue).font(.custom("Arial", fixedSize: 26))
                    HStack {
                        if page != .options {
                            Button { page = .options } label: { Label("Options", systemImage: "chevron.left").font(.custom("Arial", fixedSize: 24)) }
                        }
                        Spacer()
                        Button { isPresented = false } label: { Image(systemName: "xmark").font(.system(size: 20, weight: .black)).frame(width: 44, height: 44).contentShape(.rect) }
                            .keyboardShortcut(.cancelAction)
                            .accessibilityLabel("Close options")
                            .accessibilityIdentifier("close-options")
                    }
                    .buttonStyle(.plain)
                }
                .padding(.horizontal, 20)
                .frame(height: 76)
                Group {
                    switch page {
                    case .options: menu(theme)
                    case .contrast:
                        card(theme) {
                            ForEach(ExamContrast.allCases) { option in
                                OptionRow(title: option.label, symbol: contrast == option ? "checkmark" : nil, showsDivider: option != .yellowOnBlack) { contrast = option } trailing: { swatch(option) }
                            }
                        }
                    case .textSize:
                        card(theme) {
                            ForEach(ExamTextSize.allCases) { option in
                                OptionRow(title: option.label, symbol: textSize == option ? "checkmark" : nil, showsDivider: option != .extraLarge) { textSize = option } trailing: { EmptyView() }
                            }
                        }
                    }
                }
                .frame(maxWidth: 700)
                .padding(.horizontal, 24)
                Spacer(minLength: 0)
            }
            .font(.custom("Arial", fixedSize: 17))
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(theme[\.background])
        }
    }

    private func menu(_ theme: ExamTheme) -> some View {
        VStack(spacing: 18) {
            Button {
                isPresented = false
                onSubmissionPage()
            } label: {
                HStack(spacing: 22) {
                    Image(systemName: "paperplane")
                    Text("Go to submission page")
                    Spacer()
                    Image(systemName: "chevron.right").fontWeight(.heavy)
                }
                .foregroundStyle(theme.contrast == .blackOnWhite ? Color.white : theme[\.buttonText])
                .padding(.horizontal, 36)
                .frame(height: 74)
                .background(theme[\.brand], in: .rect(cornerRadius: 4))
                .contentShape(.rect)
            }
            .buttonStyle(.plain)
            card(theme) {
                OptionRow(title: "Contrast", symbol: "circle.lefthalf.filled", showsDivider: true) { page = .contrast } trailing: { chevron }
                    .accessibilityIdentifier("option-contrast")
                OptionRow(title: "Text size", symbol: "plus.magnifyingglass", showsDivider: false) { page = .textSize } trailing: { chevron }
                    .accessibilityIdentifier("option-text-size")
            }
            // The real exam doesn't have this row, but a practice must be possible to leave at any time.
            card(theme) {
                OptionRow(title: "Save and exit", symbol: "rectangle.portrait.and.arrow.right", showsDivider: false, action: onExit) { chevron }
                    .accessibilityIdentifier("close-activity")
            }
        }
    }

    private var chevron: some View { Image(systemName: "chevron.right").fontWeight(.heavy) }

    private func card(_ theme: ExamTheme, @ViewBuilder rows: () -> some View) -> some View {
        VStack(spacing: 0) { rows() }.overlay { RoundedRectangle(cornerRadius: 4).strokeBorder(theme[\.bannerBorder]) }
    }

    private func swatch(_ option: ExamContrast) -> some View {
        let sample = ExamTheme(contrast: option, size: .regular)
        return VStack(alignment: .leading, spacing: 4) {
            sample[\.text].frame(width: 18, height: 2)
            ForEach(0..<3, id: \.self) { _ in sample[\.text].frame(width: 44, height: 2) }
        }
        .padding(7)
        .background(sample[\.background])
        .border(sample[\.bannerBorder])
        .accessibilityHidden(true)
    }
}

private struct OptionRow<Trailing: View>: View {
    @Environment(\.examTheme) private var theme
    @State private var isHovering = false
    let title: String
    let symbol: String?
    let showsDivider: Bool
    let action: () -> Void
    @ViewBuilder let trailing: Trailing

    var body: some View {
        if let theme {
            Button(action: action) {
                HStack(spacing: 22) {
                    Image(systemName: symbol ?? "checkmark").fontWeight(.semibold).opacity(symbol == nil ? 0 : 1).frame(width: 24)
                    Text(title)
                    Spacer()
                    trailing
                }
                .padding(.leading, 32)
                .padding(.trailing, 36)
                .frame(height: 74)
                .background(isHovering ? theme[\.hover] : .clear)
                .overlay(alignment: .bottom) { if showsDivider { theme[\.bannerBorder].frame(height: 1) } }
                .contentShape(.rect)
            }
            .buttonStyle(.plain)
            .onHover { isHovering = $0 }
        }
    }
}
