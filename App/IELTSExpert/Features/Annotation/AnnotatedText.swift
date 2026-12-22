import IELTSPackKit
import SwiftUI

/// Text that can be selected, highlighted and annotated, optionally with blanks. Used by both passages and questions.
struct AnnotatedText<Blank: View>: View {
    @Environment(\.examTheme) private var theme
    @Environment(\.annotations) private var annotations
    @AppStorage(TextSize.key) private var nativeSize = TextSize.standard
    @State private var engine = TextEngine()

    let content: TextContent
    /// The fixed position of this text within the unit; annotations are stored under it.
    let anchor: String
    var style = TextStyle()
    var evidence: NSRange?
    /// For text inside an option: a click still chooses the answer, a drag selects text.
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

/// The role of the text. The two appearances use different size rules for the same role.
struct TextStyle {
    var isBold = false
    /// Native appearance only; the exam style uses a single text colour.
    var isSecondary = false
    var isCentered = false
    /// Passages use wider line spacing.
    var isArticle = false
    /// Multiple of the exam style's body size.
    var ratio: CGFloat = 1
    /// Points added to the native body size.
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
