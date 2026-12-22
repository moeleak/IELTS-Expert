import IELTSPackKit
import SwiftData
import SwiftUI

struct PassageView: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.modelContext) private var context
    @AppStorage("TextSize") private var textSize = 14.0
    @Query private var annotations: [Annotation]
    private let unit: ExamUnit
    private let passage: Passage
    private let packID: String
    private let contents: [ParagraphContent]

    init(unit: ExamUnit, passage: Passage, packID: String) {
        self.unit = unit
        self.passage = passage
        self.packID = packID
        contents = passage.paragraphs.map(ParagraphContent.init)
        let unitID = unit.id
        _annotations = Query(filter: #Predicate { $0.packID == packID && $0.unitID == unitID })
    }

    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    Text(passage.title).font(.system(size: textSize + 8, weight: .bold)).textSelection(.enabled)
                    ForEach(contents.indices, id: \.self) { paragraph($0) }
                }
                .padding(24)
                .frame(maxWidth: 820, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
            .task(id: session.evidence) {
                guard let range = session.evidence?.range, let index = contents.firstIndex(where: { $0.range(of: range) != nil }) else { return }
                withAnimation { proxy.scrollTo(index, anchor: .center) }
            }
        }
        .background(.background)
        .accessibilityIdentifier("passage")
    }

    @ViewBuilder
    private func paragraph(_ index: Int) -> some View {
        let paragraph = passage.paragraphs[index]
        VStack(alignment: .leading, spacing: 6) {
            if let slot = headingSlot(for: index) {
                OptionSlot(number: slot.number, group: slot.group, matching: slot.matching)
            }
            HStack(alignment: .top, spacing: 10) {
                if let label = paragraph.label { Text(label).font(.system(size: textSize + 1, weight: .bold)).frame(minWidth: 18, alignment: .leading) }
                ParagraphText(
                    content: contents[index], isNote: paragraph.role == .note, fontSize: textSize,
                    marks: annotations.filter { $0.paragraph == index }.map { .init(id: $0.persistentModelID, range: $0.range, note: $0.note) },
                    evidence: session.evidence.flatMap { contents[index].range(of: $0.range) },
                    onAdd: { store.annotate(unitID: unit.id, paragraph: index, range: $0, note: $1) },
                    onUpdate: update, onDelete: delete
                )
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

    /// 标题配对题的空位直接放在对应段落上方。
    private func headingSlot(for paragraph: Int) -> HeadingSlot? {
        for group in unit.groups {
            guard case .matching(let matching) = group.body, matching.headings,
                  let question = group.questions.first(where: { $0.paragraph == paragraph }) else { continue }
            return HeadingSlot(number: question.number, group: group, matching: matching)
        }
        return nil
    }

    private var store: RecordStore { RecordStore(context: context, packID: packID) }

    private func update(_ id: PersistentIdentifier, note: String?) {
        annotations.first { $0.persistentModelID == id }?.note = note
        store.save()
    }

    private func delete(_ id: PersistentIdentifier) {
        if let annotation = annotations.first(where: { $0.persistentModelID == id }) { store.delete(annotation) }
    }
}
