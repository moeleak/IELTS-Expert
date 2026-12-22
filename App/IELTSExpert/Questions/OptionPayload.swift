/// A dragged option carries its question group, so that it can't be dropped into another one.
nonisolated struct OptionPayload: Equatable {
    let groupID: String
    let label: String
    /// The original question when dragged out of a filled gap.
    var source: Int?

    var encoded: String { "\(source ?? 0)|\(groupID)|\(label)" }

    init(groupID: String, label: String, source: Int? = nil) {
        self.groupID = groupID
        self.label = label
        self.source = source
    }

    init?(_ text: String) {
        let parts = text.split(separator: "|", maxSplits: 2)
        guard parts.count == 3, let source = Int(parts[0]) else { return nil }
        self.init(groupID: String(parts[1]), label: String(parts[2]), source: source == 0 ? nil : source)
    }
}
