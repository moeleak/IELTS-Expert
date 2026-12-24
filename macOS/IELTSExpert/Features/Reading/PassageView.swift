import IELTSCore
import SwiftUI

struct PassageView: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    @AppStorage(TextSize.key) private var nativeSize = TextSize.standard
    let unit: ExamUnit
    let passage: Passage

    var body: some View {
        let contents = session.paragraphs(in: unit)
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: theme == nil ? 14 : 16) {
                    AnnotatedText(passage.title, anchor: "title", style: TextStyle(isBold: true, ratio: 1.1, extraPoints: 8))
                    ForEach(contents.indices, id: \.self) { paragraph($0, contents[$0]) }
                }
                .padding(.horizontal, theme == nil ? 24 : 16)
                .padding(.vertical, 24)
                .frame(maxWidth: theme == nil ? 820 : .infinity, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
            .task(id: session.evidence) {
                guard let evidence = session.evidence, let index = paragraphOf(paragraphs: contents, first: evidence.first, last: evidence.last) else { return }
                withAnimation { proxy.scrollTo(index, anchor: .center) }
            }
        }
        .background(theme.map { AnyShapeStyle($0[\.background]) } ?? AnyShapeStyle(.background))
        .accessibilityIdentifier("passage")
    }

    private var textSize: Double { theme.map { Double($0.points) } ?? nativeSize }

    @ViewBuilder
    private func paragraph(_ index: Int, _ content: ParagraphContent) -> some View {
        let paragraph = passage.paragraphs[index]
        VStack(alignment: .leading, spacing: 6) {
            if let gap = session.headingGap(above: index, in: unit), let group = unit.groups.first(where: { $0.id == gap.groupId }), case .matching(let matching) = group.body {
                OptionSlot(number: gap.number, group: group, matching: matching)
            }
            HStack(alignment: .firstTextBaseline, spacing: 10) {
                if let label = paragraph.label { Text(label).font(theme?.font(weight: .bold) ?? .system(size: textSize + 1, weight: .bold)).frame(minWidth: 18, alignment: .leading) }
                AnnotatedText(
                    content.text, anchor: paragraphAnchor(index: index), style: TextStyle(isSecondary: paragraph.role == .note, isArticle: true),
                    evidence: session.evidence.flatMap { content.range(first: $0.first, last: $0.last)?.range })
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .id(index)
    }
}
