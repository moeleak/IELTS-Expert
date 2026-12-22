import IELTSPackKit
import SwiftData
import SwiftUI

struct AnnotationMark: Equatable {
    var id: PersistentIdentifier
    var range: NSRange
    var note: String?
}

/// 一套题的全部批注，以及增删改的方法。由 `annotatable` 提供给其中的文字。
struct AnnotationActions {
    let marks: [String: [AnnotationMark]]
    let add: (_ anchor: String, _ range: NSRange, _ content: TextContent, _ note: String?) -> Void
    let update: (PersistentIdentifier, String?) -> Void
    let delete: (PersistentIdentifier) -> Void
    /// 机考界面在右侧面板中打开笔记。
    let open: (PersistentIdentifier) -> Void
}

extension EnvironmentValues {
    /// 为 nil 时文字只能选中和拷贝。
    @Entry var annotations: AnnotationActions?
}

extension View {
    /// 让其中的文字可以高亮和加笔记。
    func annotatable(unitID: String, packID: String) -> some View { modifier(AnnotationScope(unitID: unitID, packID: packID)) }
}

private struct AnnotationScope: ViewModifier {
    @Environment(\.modelContext) private var context
    @Environment(ExamNotes.self) private var notes: ExamNotes?
    @Query private var annotations: [Annotation]
    private let unitID: String
    private let packID: String

    init(unitID: String, packID: String) {
        self.unitID = unitID
        self.packID = packID
        _annotations = Query(filter: #Predicate<Annotation> { $0.packID == packID && $0.unitID == unitID })
    }

    func body(content: Content) -> some View {
        let store = RecordStore(context: context, packID: packID)
        content.environment(\.annotations, AnnotationActions(
            marks: Dictionary(grouping: annotations, by: \.key).mapValues { $0.map { AnnotationMark(id: $0.persistentModelID, range: $0.range, note: $0.note) } },
            add: { anchor, range, content, note in
                let annotation = store.annotate(unitID: unitID, anchor: anchor, range: range, in: content, note: note)
                if note != nil { notes?.open(annotation.persistentModelID) }
            },
            update: { id, note in
                annotations.first { $0.persistentModelID == id }?.note = note
                store.save()
            },
            delete: { id in if let annotation = annotations.first(where: { $0.persistentModelID == id }) { store.delete(annotation) } },
            open: { notes?.open($0) }))
    }
}
