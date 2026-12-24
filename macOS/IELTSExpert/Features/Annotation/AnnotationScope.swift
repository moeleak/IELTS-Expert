import IELTSCore
import SwiftUI

struct AnnotationMark: Equatable {
    var id: Int64
    var range: NSRange
    var note: String?
}

/// All annotations of a unit and the ways to change them. `annotatable` provides it to the text inside.
struct AnnotationActions {
    let marks: [String: [AnnotationMark]]
    let add: (_ anchor: String, _ range: NSRange, _ text: String, _ note: String?) -> Void
    let update: (Int64, String?) -> Void
    let delete: (Int64) -> Void
    /// The exam style opens notes in the panel on the right.
    let open: (Int64) -> Void
}

extension EnvironmentValues {
    /// When nil, text can only be selected and copied.
    @Entry var annotations: AnnotationActions?
}

extension View {
    /// Lets the text inside be highlighted and annotated.
    func annotatable(unitID: String) -> some View { modifier(AnnotationScope(unitID: unitID)) }
}

private struct AnnotationScope: ViewModifier {
    @Environment(RecordStore.self) private var store
    @Environment(ExamNotes.self) private var notes: ExamNotes?
    let unitID: String

    func body(content: Content) -> some View {
        content.environment(\.annotations, AnnotationActions(
            marks: Dictionary(grouping: store.annotations(unitID: unitID), by: \.anchor).mapValues { $0.map { AnnotationMark(id: $0.id, range: $0.range.range, note: $0.note) } },
            add: { anchor, range, text, note in
                let id = store.annotate(unitID: unitID, anchor: anchor, range: TextSpan(range), in: text, note: note)
                if note != nil, let id { notes?.open(id) }
            },
            update: { id, note in store.updateNote(id, to: note) },
            delete: { id in store.deleteAnnotation(id) },
            open: { id in notes?.open(id) }))
    }
}
