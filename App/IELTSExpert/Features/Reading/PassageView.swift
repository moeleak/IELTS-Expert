import IELTSPackKit
import SwiftUI

struct PassageView: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    @AppStorage(TextSize.key) private var nativeSize = TextSize.standard
    private let unit: ExamUnit
    private let passage: Passage
    private let contents: [ParagraphContent]

    init(unit: ExamUnit, passage: Passage) {
        self.unit = unit
        self.passage = passage
        contents = passage.paragraphs.map(ParagraphContent.init)
    }

    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: theme == nil ? 14 : 16) {
                    AnnotatedText(passage.title, anchor: "title", style: TextStyle(isBold: true, ratio: 1.1, extraPoints: 8))
                    ForEach(contents.indices, id: \.self) { paragraph($0) }
                }
                .padding(.horizontal, theme == nil ? 24 : 16)
                .padding(.vertical, 24)
                .frame(maxWidth: theme == nil ? 820 : .infinity, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
            .task(id: session.evidence) {
                guard let range = session.evidence?.range, let index = contents.firstIndex(where: { $0.range(of: range) != nil }) else { return }
                withAnimation { proxy.scrollTo(index, anchor: .center) }
            }
        }
        .background(theme.map { AnyShapeStyle($0[\.background]) } ?? AnyShapeStyle(.background))
        .accessibilityIdentifier("passage")
    }

    private var textSize: Double { theme.map { Double($0.points) } ?? nativeSize }

    @ViewBuilder
    private func paragraph(_ index: Int) -> some View {
        let paragraph = passage.paragraphs[index]
        VStack(alignment: .leading, spacing: 6) {
            if let slot = headingSlot(for: index) {
                OptionSlot(number: slot.number, group: slot.group, matching: slot.matching)
            }
            HStack(alignment: .firstTextBaseline, spacing: 10) {
                if let label = paragraph.label { Text(label).font(theme?.font(weight: .bold) ?? .system(size: textSize + 1, weight: .bold)).frame(minWidth: 18, alignment: .leading) }
                AnnotatedText(
                    TextContent(contents[index].text), anchor: Annotation.key(paragraph: index), style: TextStyle(isSecondary: paragraph.role == .note, isArticle: true),
                    evidence: session.evidence.flatMap { contents[index].range(of: $0.range) })
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .id(index)
    }

    private struct HeadingSlot {
        let number: Int
        let group: QuestionGroup
        let matching: QuestionGroup.Matching
    }

    /// The gaps of heading questions sit right above their paragraphs.
    private func headingSlot(for paragraph: Int) -> HeadingSlot? {
        for group in unit.groups {
            guard case .matching(let matching) = group.body, matching.headings,
                  let question = group.questions.first(where: { $0.paragraph == paragraph }) else { continue }
            return HeadingSlot(number: question.number, group: group, matching: matching)
        }
        return nil
    }
}
