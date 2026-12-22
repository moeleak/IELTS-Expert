import Foundation

/// What the import found. No pack is written while `problems` isn't empty.
struct ImportReport: Codable, Sendable {
    var problems: [String] = []
    var fixes: [String] = []
    var skipped: [String] = []
    var unknownTags: Set<String> = []
    var unknownEntities: Set<String> = []

    mutating func merge(_ other: ImportReport) {
        problems += other.problems
        fixes += other.fixes
        skipped += other.skipped
        unknownTags.formUnion(other.unknownTags)
        unknownEntities.formUnion(other.unknownEntities)
    }

    mutating func absorb(_ converter: HTMLConverter) {
        unknownTags.formUnion(converter.unknownTags)
        unknownEntities.formUnion(converter.unknownEntities)
    }
}
