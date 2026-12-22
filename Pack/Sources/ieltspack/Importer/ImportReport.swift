import Foundation

/// 导入过程中的发现。`problems` 不为空时不生成题库包。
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
