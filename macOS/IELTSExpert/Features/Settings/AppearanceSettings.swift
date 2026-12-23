import SwiftUI

/// Chooses the appearance of the exam screens and adjusts the options of each.
struct AppearanceSettings: View {
    @AppStorage(ExamAppearance.key) private var appearance = ExamAppearance.computer
    @AppStorage(ExamContrast.key) private var contrast = ExamContrast.blackOnWhite
    @AppStorage(ExamTextSize.key) private var examTextSize = ExamTextSize.regular
    @AppStorage(TextSize.key) private var textSize = TextSize.standard

    var body: some View {
        Form {
            Section {
                HStack(alignment: .top, spacing: 16) {
                    ForEach(ExamAppearance.allCases) { option in
                        AppearanceCard(option: option, contrast: contrast, isSelected: appearance == option) { appearance = option }
                    }
                }
                .padding(.vertical, 6)
            } header: {
                Text("Exam Style")
            } footer: {
                Text(appearance.summary).font(.caption).foregroundStyle(.secondary).frame(maxWidth: .infinity, alignment: .leading)
            }
            if appearance == .computer {
                Section("Computer-Delivered IELTS") {
                    Picker("Contrast", selection: $contrast) { ForEach(ExamContrast.allCases) { Text($0.localizedLabel).tag($0) } }
                    Picker("Text Size", selection: $examTextSize) { ForEach(ExamTextSize.allCases) { Text($0.localizedLabel).tag($0) } }
                }
            }
            Section(appearance == .computer ? "Reviews, Intensive Listening and Recall" : "macOS") {
                LabeledContent("Text Size") {
                    HStack(spacing: 10) {
                        TextSizeSlider(size: $textSize)
                        Text("\(Int(textSize))").monospacedDigit().frame(width: 22, alignment: .trailing)
                    }
                    .frame(width: 260)
                }
            }
        }
        .formStyle(.grouped)
    }
}

private extension ExamContrast {
    var localizedLabel: String {
        switch self {
        case .blackOnWhite: String(localized: "Black on White")
        case .whiteOnBlack: String(localized: "White on Black")
        case .yellowOnBlack: String(localized: "Yellow on Black")
        }
    }
}

private extension ExamTextSize {
    var localizedLabel: String {
        switch self {
        case .regular: String(localized: "Regular")
        case .large: String(localized: "Large")
        case .extraLarge: String(localized: "Extra Large")
        }
    }
}

/// An appearance option with a thumbnail.
private struct AppearanceCard: View {
    let option: ExamAppearance
    let contrast: ExamContrast
    let isSelected: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            VStack(spacing: 8) {
                Group {
                    switch option {
                    case .computer: ComputerThumbnail(theme: ExamTheme(contrast: contrast, size: .regular))
                    case .native: NativeThumbnail()
                    }
                }
                .frame(height: 128)
                .clipShape(.rect(cornerRadius: 8))
                .overlay { RoundedRectangle(cornerRadius: 8).strokeBorder(.separator) }
                .padding(3)
                .overlay { RoundedRectangle(cornerRadius: 11).strokeBorder(isSelected ? AnyShapeStyle(.tint) : AnyShapeStyle(.clear), lineWidth: 3) }
                Label(option.label, systemImage: isSelected ? "checkmark.circle.fill" : "circle")
                    .foregroundStyle(isSelected ? AnyShapeStyle(.tint) : AnyShapeStyle(.secondary))
            }
            .frame(maxWidth: .infinity)
            .contentShape(.rect)
        }
        .buttonStyle(.plain)
        .accessibilityLabel(option.label)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier("appearance-\(option.rawValue)")
    }
}

/// A few lines standing in for text.
private struct TextLines: View {
    let widths: [CGFloat]
    let color: Color

    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            ForEach(Array(widths.enumerated()), id: \.offset) { Capsule().fill(color).frame(width: $0.element, height: 3) }
        }
    }
}

private struct ComputerThumbnail: View {
    let theme: ExamTheme

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                RoundedRectangle(cornerRadius: 1).fill(theme[\.brand]).frame(width: 30, height: 7)
                Spacer()
                Image(systemName: "line.3.horizontal").font(.system(size: 8, weight: .bold))
            }
            .padding(.horizontal, 8)
            .frame(height: 18)
            theme[\.hairline].frame(height: 1)
            theme[\.banner].frame(height: 14).border(theme[\.bannerBorder], width: 0.5).padding(6)
            HStack(alignment: .top, spacing: 8) {
                TextLines(widths: [70, 80, 74, 80, 52], color: theme[\.text].opacity(0.55)).frame(maxWidth: .infinity, alignment: .leading)
                theme[\.control].frame(width: 1.5)
                VStack(alignment: .leading, spacing: 5) {
                    RoundedRectangle(cornerRadius: 1.5).strokeBorder(theme[\.accent], lineWidth: 1.5).frame(width: 12, height: 9)
                    theme[\.selected].frame(height: 10)
                    TextLines(widths: [58, 50], color: theme[\.text].opacity(0.55))
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.horizontal, 8)
            Spacer(minLength: 0)
            HStack(alignment: .top, spacing: 2) {
                ForEach(0..<9, id: \.self) { (index: Int) in (index < 3 ? theme[\.answered] : theme[\.track]).frame(width: 12, height: 2) }
                Spacer()
                theme[\.submit].frame(width: 20, height: 14)
            }
            .frame(height: 14, alignment: .top)
        }
        .foregroundStyle(theme[\.text])
        .background(theme[\.background])
    }
}

private struct NativeThumbnail: View {
    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 4) {
                ForEach([Color.red, .yellow, .green], id: \.self) { Circle().fill($0).frame(width: 6, height: 6) }
                Spacer()
                Capsule().fill(.quaternary).frame(width: 20, height: 9)
                Capsule().fill(.tint).frame(width: 26, height: 9)
            }
            .padding(.horizontal, 8)
            .frame(height: 20)
            HStack(alignment: .top, spacing: 8) {
                TextLines(widths: [70, 80, 74, 80, 52], color: .secondary.opacity(0.5)).frame(maxWidth: .infinity, alignment: .leading)
                VStack(alignment: .leading, spacing: 6) {
                    RoundedRectangle(cornerRadius: 4).fill(.tint.opacity(0.2)).frame(height: 14)
                    RoundedRectangle(cornerRadius: 4).fill(.quaternary).frame(height: 14)
                    RoundedRectangle(cornerRadius: 4).fill(.quaternary).frame(height: 14)
                }
                .frame(maxWidth: .infinity)
            }
            .padding(8)
            Spacer(minLength: 0)
            HStack(spacing: 4) { ForEach(0..<9, id: \.self) { (index: Int) in Circle().fill(index < 3 ? AnyShapeStyle(.tint) : AnyShapeStyle(.quaternary)).frame(width: 8, height: 8) } }
                .padding(.bottom, 7)
        }
        .background(.background)
    }
}
