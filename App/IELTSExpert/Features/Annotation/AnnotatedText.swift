import IELTSPackKit
import SwiftUI

/// 可以选中、高亮和加笔记的文字，可带填空位。文章和题目都用它显示。
struct AnnotatedText<Blank: View>: View {
    @Environment(\.examTheme) private var theme
    @Environment(\.annotations) private var annotations
    @AppStorage(TextSize.key) private var nativeSize = TextSize.standard
    @State private var engine = TextEngine()

    let content: TextContent
    /// 这段文字在本套题中的固定位置，批注按它保存。
    let anchor: String
    var style = TextStyle()
    var evidence: NSRange?
    /// 文字在选项里时，点按仍然是选择答案，拖动才是选中文字。
    var onClick: (() -> Void)?
    @ViewBuilder let blank: (Int) -> Blank

    var body: some View {
        let metrics = metrics
        InlineTextLayout(engine: engine, content: content, metrics: metrics) {
            SelectableText(
                engine: engine, content: content, metrics: metrics, isSecondary: style.isSecondary, theme: theme,
                marks: annotations?.marks[anchor] ?? [], evidence: evidence, anchor: anchor, annotations: annotations, onClick: onClick)
            ForEach(content.blanks, id: \.number) { blank($0.number) }
        }
    }

    private var metrics: TextMetrics {
        let points = theme.map { $0.points * style.ratio } ?? nativeSize + style.extraPoints
        return TextMetrics(
            isArial: theme != nil, points: points, isBold: style.isBold,
            lineSpacing: (points * (theme != nil || style.isArticle ? 0.35 : 0.18)).rounded(), isCentered: style.isCentered)
    }
}

/// 文字的用途。同一段文字在两种外观中的字号规则不同。
struct TextStyle {
    var isBold = false
    /// 仅用于原生界面，机考界面的文字都是同一种颜色。
    var isSecondary = false
    var isCentered = false
    /// 文章的行距更大。
    var isArticle = false
    /// 相对机考正文字号的倍数。
    var ratio: CGFloat = 1
    /// 比原生正文大几号。
    var extraPoints: CGFloat = 0

    static let title = TextStyle(isBold: true, ratio: 1.1, extraPoints: 1)
}

extension AnnotatedText where Blank == EmptyView {
    init(_ content: TextContent, anchor: String, style: TextStyle = TextStyle(), evidence: NSRange? = nil, onClick: (() -> Void)? = nil) {
        self.init(content: content, anchor: anchor, style: style, evidence: evidence, onClick: onClick) { _ in EmptyView() }
    }

    init(_ inlines: [Inline], anchor: String, style: TextStyle = TextStyle()) { self.init(TextContent(inlines), anchor: anchor, style: style) }

    init(_ text: String, anchor: String, style: TextStyle = TextStyle(), onClick: (() -> Void)? = nil) {
        self.init(TextContent(text), anchor: anchor, style: style, onClick: onClick)
    }
}
