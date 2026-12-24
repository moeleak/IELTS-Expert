import IELTSCore
import SwiftUI

extension SidebarSection {
    var symbol: String {
        switch self {
        case .listening: "headphones"
        case .reading: "book"
        case .writing: "pencil.line"
        case .intensive: "waveform"
        case .spelling: "character.cursor.ibeam"
        case .recall: "text.book.closed"
        case .mock: "timer"
        case .history: "clock.arrow.circlepath"
        case .mistakes: "xmark.circle"
        }
    }
}

extension Subject {
    var symbol: String {
        switch self {
        case .listening: "headphones"
        case .reading: "book"
        case .writing: "pencil.line"
        }
    }
}

extension ExplanationKind {
    var symbol: String {
        switch self {
        case .analysis: "lightbulb"
        case .quote: "quote.opening"
        case .trap: "exclamationmark.triangle"
        }
    }

    var tint: Color {
        switch self {
        case .analysis: .blue
        case .quote: .green
        case .trap: .orange
        }
    }
}

extension TimeInterval {
    /// Such as "9:05" or "1:02:30".
    var clock: String { clockText(seconds: self) }
}

extension UInt64 {
    /// Such as "3.21 GB".
    var formattedSize: String { fileSize(bytes: Int64(clamping: self)) }
}

extension View {
    /// Liquid Glass on macOS 26, a standard material on earlier systems.
    @ViewBuilder
    func floatingSurface(cornerRadius: CGFloat = 16) -> some View {
        if #available(macOS 26, *) {
            glassEffect(.regular, in: .rect(cornerRadius: cornerRadius))
        } else {
            background(.regularMaterial, in: .rect(cornerRadius: cornerRadius))
                .overlay { RoundedRectangle(cornerRadius: cornerRadius).strokeBorder(.separator) }
                .shadow(color: .black.opacity(0.08), radius: 8, y: 2)
        }
    }

    /// Controls above a list, which scrolls behind them.
    @ViewBuilder
    func topBar(@ViewBuilder _ controls: () -> some View) -> some View {
        if #available(macOS 26, *) {
            safeAreaBar(edge: .top, spacing: 0, content: controls)
        } else {
            safeAreaInset(edge: .top, spacing: 0) { controls().frame(maxWidth: .infinity).background(.bar) }
        }
    }
}
