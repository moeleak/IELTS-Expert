import SwiftUI

/// 做题界面的外观，在设置中选择。只影响作答，交卷后的复盘始终使用原生界面。
nonisolated enum ExamAppearance: String, CaseIterable, Identifiable {
    /// 仿照雅思机考。
    case computer
    /// macOS 原生。
    case native

    static let key = "ExamAppearance"

    var id: Self { self }

    var label: String {
        switch self {
        case .computer: "雅思机考"
        case .native: "macOS 原生"
        }
    }

    var summary: String {
        switch self {
        case .computer: "版式、配色和操作仿照雅思机考。复盘使用原生界面。"
        case .native: "使用 macOS 标准控件，跟随系统的浅色或深色外观。"
        }
    }
}

/// 机考 Options 中的三档文字大小，数值为正文字号。
nonisolated enum ExamTextSize: Int, CaseIterable, Identifiable {
    case regular = 16
    case large = 19
    case extraLarge = 22

    static let key = "ExamTextSize"

    var id: Self { self }

    var label: String {
        switch self {
        case .regular: "Regular"
        case .large: "Large"
        case .extraLarge: "Extra large"
        }
    }

    func stepped(by offset: Int) -> Self {
        let all = Self.allCases
        let index = (all.firstIndex(of: self) ?? 0) + offset
        return all[min(max(0, index), all.count - 1)]
    }
}

/// 机考 Options 中的三种配色。
nonisolated enum ExamContrast: String, CaseIterable, Identifiable {
    case blackOnWhite, whiteOnBlack, yellowOnBlack

    static let key = "ExamContrast"

    var id: Self { self }

    var label: String {
        switch self {
        case .blackOnWhite: "Black on white"
        case .whiteOnBlack: "White on black"
        case .yellowOnBlack: "Yellow on black"
        }
    }
}

/// 原生界面的文字大小。
nonisolated enum TextSize {
    static let key = "TextSize"
    static let standard = 14.0
    static let range = 11.0...22.0

    static func stepped(_ size: Double, by offset: Double) -> Double { min(max(range.lowerBound, size + offset), range.upperBound) }
}
