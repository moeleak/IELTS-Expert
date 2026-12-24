import Observation

/// The notes panel of the exam style: whether it is open, what it lists, and which note gets the cursor next.
@Observable
public final class ExamNotes: Synced {
    @ObservationIgnored public let core: CoreExamNotes

    /// In the order of the text, not of writing.
    public private(set) var items: [NoteItem] = []
    /// The note to write next. Its row takes the cursor as soon as it appears, and then calls `focused()`.
    public private(set) var requested: Int64?
    private var isShown = false

    @ObservationIgnored private let group: SyncGroup
    @ObservationIgnored private var revision: UInt64?

    init(_ core: CoreExamNotes, group: SyncGroup) {
        self.core = core
        self.group = group
        sync()
    }

    public var isPresented: Bool {
        get { isShown }
        set { group.change { core.setPresented(isPresented: newValue) } }
    }

    /// Opens the panel at a note, after a click on it or when it was just added.
    public func open(_ id: Int64) { group.change { core.open(id: id) } }
    public func focused() { group.change { core.focused() } }
    /// A note may be empty here, unlike in the native appearance.
    public func write(_ text: String, to id: Int64) { group.change { core.write(id: id, text: text) } }
    public func delete(_ id: Int64) { group.change { core.delete(id: id) } }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.items, to: state.items)
        update(\.requested, to: state.requested)
        update(\.isShown, to: state.isPresented)
    }
}
