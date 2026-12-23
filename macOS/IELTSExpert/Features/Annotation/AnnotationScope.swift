import IELTSPackKit
import SwiftData
import SwiftUI

struct AnnotationMark: Equatable {
    var id: PersistentIdentifier
    var range: NSRange
    var note: String?
}

/// All annotations of a unit and the ways to change them. `annotatable` provides it to the text inside.
struct AnnotationActions {
    let marks: [String: [AnnotationMark]]
    let add: (_ anchor: String, _ range: NSRange, _ content: TextContent, _ note: String?) -> Void
    let update: (PersistentIdentifier, String?) -> Void
    let delete: (PersistentIdentifier) -> Void
    /// The exam style opens notes in the panel on the right.
    let open: (PersistentIdentifier) -> Void
}

extension EnvironmentValues {
    /// When nil, text can only be selected and copied.
    @Entry var annotations: AnnotationActions?
}

extension View {
    /// Lets the text inside be highlighted and annotated.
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
                if note != nil { notes?.open(annotation) }
            },
            update: { id, note in
                annotations.first { $0.persistentModelID == id }?.note = note
                store.save()
            },
            delete: { id in if let annotation = annotations.first(where: { $0.persistentModelID == id }) { store.delete(annotation) } },
            open: { id in if let annotation = annotations.first(where: { $0.persistentModelID == id }) { notes?.open(annotation) } }))
    }
}
