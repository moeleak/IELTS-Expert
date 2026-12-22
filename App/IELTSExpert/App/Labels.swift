import IELTSPackKit
import SwiftUI

extension Subject {
    var label: String {
        switch self {
        case .listening: "听力"
        case .reading: "阅读"
        case .writing: "写作"
        }
    }

    var symbol: String {
        switch self {
        case .listening: "headphones"
        case .reading: "book"
        case .writing: "pencil.line"
        }
    }

    var partName: String { self == .reading ? "Passage" : "Part" }
}

extension QuestionKind {
    var label: String {
        switch self {
        case .completion: "填空"
        case .singleChoice: "单选"
        case .judgement: "判断"
        case .multiChoice: "多选"
        case .matching: "配对"
        case .headings: "段落标题"
        case .labelling: "地图标注"
        case .paragraphLocating: "段落定位"
        }
    }
}

extension WritingTask.Category {
    var label: String {
        switch self {
        case .dataChart: "数据图"
        case .map: "地图"
        case .process: "流程图"
        case .diagram: "示意图"
        case .opinion: "观点"
        case .discussion: "双边讨论"
        case .report: "报告"
        case .mixed: "混合"
        case .comparison: "比较"
        case .advantageDisadvantage: "利弊"
        }
    }
}

extension Explanation.Kind {
    var label: String {
        switch self {
        case .analysis: "解析"
        case .quote: "原句"
        case .trap: "干扰"
        }
    }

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
    var clock: String {
        let seconds = Int(self.rounded(.down))
        let (h, m, s) = (seconds / 3600, seconds / 60 % 60, seconds % 60)
        return h > 0 ? String(format: "%d:%02d:%02d", h, m, s) : String(format: "%d:%02d", m, s)
    }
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
}
