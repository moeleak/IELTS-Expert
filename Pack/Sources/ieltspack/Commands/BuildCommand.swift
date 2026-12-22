import Foundation
import IELTSPackKit

enum BuildCommand {
    static let packID = "ielts-expert.main"

    static func run(_ arguments: inout Arguments) async throws {
        let root = URL(fileURLWithPath: try arguments.required("data 目录"), isDirectory: true)
        let output = URL(fileURLWithPath: try arguments.requiredOption("-o"), isDirectory: true)
        let version = try arguments.requiredOption("--version")
        guard SemanticVersion(version) != nil else { throw UsageError(message: "版本号应为以点分隔的数字，例如 2026.12.22") }
        try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)

        let content = try await Importer(root: root).run()
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let pretty = JSONEncoder()
        pretty.outputFormatting = [.sortedKeys, .withoutEscapingSlashes, .prettyPrinted]
        try pretty.encode(content.report).write(to: output.appendingPathComponent("import-report.json"), options: .atomic)
        guard content.report.problems.isEmpty else {
            throw UsageError(message: "发现 \(content.report.problems.count) 个问题，未生成题库包：\n" + content.report.problems.prefix(20).joined(separator: "\n"))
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

        print("已生成 \(file.path)")
        print("听力 \(counts.listening) · 阅读 \(counts.reading) · 写作 \(counts.writing) · 拼写 \(counts.spelling) · 机经 \(counts.recall) · 题目 \(counts.questions) · 媒体 \(counts.media)")
        print("条目 \(header.entryCount) · \(header.fileLength) 字节 · 文件尾 \(header.fileLength - header.tailOffset) 字节")
        let report = content.report
        print("修正 \(report.fixes.count) · 跳过 \(report.skipped.count) · 未知标签 \(report.unknownTags.sorted()) · 未知实体 \(report.unknownEntities.sorted())")
    }
}
