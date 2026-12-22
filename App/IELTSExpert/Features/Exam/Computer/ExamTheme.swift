import AppKit
import SwiftUI

extension EnvironmentValues {
    /// Colours and text size of the exam style. Nil in the native appearance; question controls choose their look by it.
    @Entry var examTheme: ExamTheme?
}

struct ExamTheme: Equatable {
    let contrast: ExamContrast
    let size: ExamTextSize

    /// Body text size.
    var points: CGFloat { CGFloat(size.rawValue) }
    var scale: CGFloat { points / CGFloat(ExamTextSize.regular.rawValue) }
    var lineSpacing: CGFloat { points * 0.35 }
    var colorScheme: ColorScheme { contrast == .blackOnWhite ? .light : .dark }

    func font(_ ratio: CGFloat = 1, weight: Font.Weight = .regular) -> Font { .custom("Arial", fixedSize: points * ratio).weight(weight) }

    subscript(color: KeyPath<Palette, UInt32>) -> Color { Color(nsColor: nsColor(color)) }

    func nsColor(_ color: KeyPath<Palette, UInt32>) -> NSColor {
        let hex = palette[keyPath: color]
        return NSColor(srgbRed: CGFloat(hex >> 16 & 0xFF) / 255, green: CGFloat(hex >> 8 & 0xFF) / 255, blue: CGFloat(hex & 0xFF) / 255, alpha: 1)
    }

    private var palette: Palette {
        switch contrast {
        case .blackOnWhite: .blackOnWhite
        case .whiteOnBlack: .whiteOnBlack
        case .yellowOnBlack: .yellowOnBlack
        }
    }

    nonisolated struct Palette: Sendable {
        var background: UInt32, text: UInt32, navigation: UInt32, faint: UInt32, brand: UInt32
        var banner: UInt32, bannerBorder: UInt32, hairline: UInt32
        /// The blue frame around the current question.
        var accent: UInt32
        var selected: UInt32, hover: UInt32, mark: UInt32
        /// Borders of text fields and the split handle.
        var control: UInt32
        var chip: UInt32
        var button: UInt32, buttonText: UInt32, previousButton: UInt32, disabledButton: UInt32, submit: UInt32
        /// The line above a question number, which changes colour once answered.
        var track: UInt32, answered: UInt32
        var highlight: UInt32 = 0x7D4A5A, note: UInt32 = 0x1D45C0, annotatedText: UInt32 = 0xFFFFFF

        static let blackOnWhite = Palette(
            background: 0xFFFFFF, text: 0x000000, navigation: 0x333333, faint: 0x757575, brand: 0xD7182A,
            banner: 0xF1F2EC, bannerBorder: 0xD5D5D5, hairline: 0xC4C4C4,
            accent: 0x418EC8, selected: 0xBBD8F0, hover: 0xE3E3E3, mark: 0x0B6FEA,
            control: 0x535353, chip: 0x919191,
            button: 0x000000, buttonText: 0xFFFFFF, previousButton: 0x4A4A4A, disabledButton: 0xDDDDDD, submit: 0xEFEFEF,
            track: 0xD7D7D7, answered: 0x358E14)

        static let whiteOnBlack = Palette(
            background: 0x000000, text: 0xFFFFFF, navigation: 0xCCCCCC, faint: 0x8A8A8A, brand: 0xFFFFFF,
            banner: 0x000000, bannerBorder: 0xD5D5D5, hairline: 0x3B3B3B,
            accent: 0xBE7139, selected: 0x44270F, hover: 0x1C1C1C, mark: 0xF49015,
            control: 0xACACAC, chip: 0x919191,
            button: 0xFFFFFF, buttonText: 0x000000, previousButton: 0xB5B5B5, disabledButton: 0x515151, submit: 0x101010,
            track: 0x4A4A4A, answered: 0xCA71EB)

        static let yellowOnBlack = Palette(
            background: 0x000000, text: 0xFFFF00, navigation: 0xFFFF00, faint: 0xC1C1C1, brand: 0xFFFF00,
            banner: 0x000000, bannerBorder: 0xD5D5D5, hairline: 0x666666,
            accent: 0x00FFFF, selected: 0x002B2B, hover: 0x1F1F00, mark: 0x00FFFF,
            control: 0xFFFF00, chip: 0xC1C1C1,
            button: 0xFFFF00, buttonText: 0x000000, previousButton: 0xB3B300, disabledButton: 0x515151, submit: 0x404000,
            track: 0x808000, answered: 0xFF0DFF)
    }
}
