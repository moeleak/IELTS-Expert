/// A dragged option carries its question group, so that it can't be dropped into another one.
nonisolated struct OptionPayload: Equatable {
    let groupID: String
    let label: String
    /// The original question when dragged out of a filled gap.
    var source: Int?
}
