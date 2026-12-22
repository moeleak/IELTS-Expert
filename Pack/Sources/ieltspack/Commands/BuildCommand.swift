import Foundation
import IELTSPackKit

enum BuildCommand {
    static let packID = "ielts-expert.main"

    static func run(_ arguments: inout Arguments) async throws {
        let root = URL(fileURLWithPath: try arguments.required("data directory"), isDirectory: true)
        let output = URL(fileURLWithPath: try arguments.requiredOption("-o"), isDirectory: true)
        let version = try arguments.requiredOption("--version")
        guard SemanticVersion(version) != nil else { throw UsageError(message: "The version must be numbers separated by dots, such as 2026.12.22") }
        try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)

        let content = try await Importer(root: root).run()
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let pretty = JSONEncoder()
        pretty.outputFormatting = [.sortedKeys, .withoutEscapingSlashes, .prettyPrinted]
        try pretty.encode(content.report).write(to: output.appendingPathComponent("import-report.json"), options: .atomic)
        guard content.report.problems.isEmpty else {
            throw UsageError(message: "Found \(content.report.problems.count) problems, no pack was written:\n" + content.report.problems.prefix(20).joined(separator: "\n"))
        }

        let file = output.appendingPathComponent("IELTS-Expert-\(version).ieltspack")
        let writer = try PackWriter(destination: file)
        for (path, source) in content.media.sorted(by: { $0.key < $1.key }) {
            let data = try Data(contentsOf: root.appendingPathComponent("assets").appendingPathComponent(source))
            try writer.add(data, path: path, kind: MediaPath.kind(path))
        }
        func add(_ value: some Encodable, _ path: String) throws { try writer.add(try encoder.encode(value), path: path, kind: .json) }
        for item in content.transcripts { try add(item.transcript, PackPath.transcript(item.id)) }
        for unit in content.exams { try add(unit, PackPath.exam(unit.id)) }
        for task in content.writing { try add(task, PackPath.writing(task.id)) }
        for set in content.spelling { try add(set, PackPath.spelling(set.id)) }
        for document in content.recall { try add(document, PackPath.recall(document.id)) }

        var counts = PackManifest.Counts()
        counts.listening = content.exams.count { $0.subject == .listening }
        counts.reading = content.exams.count { $0.subject == .reading }
        counts.writing = content.writing.count
        counts.spelling = content.spelling.count
        counts.recall = content.recall.count
        counts.questions = content.exams.reduce(0) { $0 + $1.questions.count }
        counts.media = content.media.count
        writer.beginTail()
        try add(content.catalog, PackPath.catalog)
        try add(PackManifest(packID: packID, contentVersion: version, title: "IELTS Expert 题库", createdAt: ISO8601DateFormatter().string(from: Date()), counts: counts), PackPath.manifest)
        let header = try writer.finish()

        let release = PackRelease(packID: packID, version: version, file: file.lastPathComponent, size: header.fileLength, minimumAppVersion: arguments.option("--min-app") ?? "1.0.0")
        try pretty.encode(release).write(to: output.appendingPathComponent(PackRelease.fileName), options: .atomic)

        print("Created \(file.path)")
        print("listening \(counts.listening) · reading \(counts.reading) · writing \(counts.writing) · spelling \(counts.spelling) · recall \(counts.recall) · questions \(counts.questions) · media \(counts.media)")
        print("entries \(header.entryCount) · \(header.fileLength) bytes · tail \(header.fileLength - header.tailOffset) bytes")
        let report = content.report
        print("fixed \(report.fixes.count) · skipped \(report.skipped.count) · unknown tags \(report.unknownTags.sorted()) · unknown entities \(report.unknownEntities.sorted())")
    }
}
