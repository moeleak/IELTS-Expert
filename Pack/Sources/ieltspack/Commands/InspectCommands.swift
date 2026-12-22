import Foundation
import IELTSPackKit

enum InfoCommand {
    static func run(_ arguments: inout Arguments) async throws {
        let reader = try await PackReader(contentsOf: URL(fileURLWithPath: try arguments.required("题库包")))
        let manifest = reader.manifest
        print("\(manifest.title)  版本 \(manifest.contentVersion)  格式 \(reader.header.major).\(reader.header.minor)  \(manifest.packID)")
        print("生成于 \(manifest.createdAt)，共 \(reader.header.fileLength) 字节，\(reader.index.entries.count) 个条目")
        let groups = Dictionary(grouping: reader.index.entries) { String($0.path.split(separator: "/")[0]) }
        for (name, entries) in groups.sorted(by: { $0.key < $1.key }) {
            print("  \(name)  \(entries.count) 个，\(entries.reduce(0) { $0 + $1.length }) 字节")
        }
    }
}

enum ExtractCommand {
    static func run(_ arguments: inout Arguments) async throws {
        let reader = try await PackReader(contentsOf: URL(fileURLWithPath: try arguments.required("题库包")))
        let data = try await reader.data(at: try arguments.required("包内路径"))
        if let output = arguments.option("-o") { try data.write(to: URL(fileURLWithPath: output)) } else { FileHandle.standardOutput.write(data) }
    }
}

/// Checks the CRC of every entry, decodes all JSON and verifies references.
enum VerifyCommand {
    static func run(_ arguments: inout Arguments) async throws {
        let reader = try await PackReader(contentsOf: URL(fileURLWithPath: try arguments.required("题库包")))
        let entries = reader.index.entries
        let workers = max(2, ProcessInfo.processInfo.activeProcessorCount)
        try await withThrowingTaskGroup(of: Void.self) { group in
            for worker in 0..<workers {
                group.addTask {
                    for i in stride(from: worker, to: entries.count, by: workers) { _ = try await reader.data(at: entries[i].path) }
                }
            }
            try await group.waitForAll()
        }

        let catalog = try await reader.catalog()
        var used: Set<String> = [PackPath.manifest, PackPath.catalog]
        var problems: [String] = []
        func use(_ path: String?, in owner: String) {
            guard let path else { return }
            used.insert(path)
            if reader.index[path] == nil { problems.append("\(owner) 引用了不存在的 \(path)") }
        }
        use(catalog.introAudio, in: "目录")
        use(catalog.outroAudio, in: "目录")
        var questions = 0
        for summary in catalog.exams {
            let unit = try await reader.exam(summary.id)
            use(PackPath.exam(unit.id), in: "目录")
            questions += unit.questions.count
            summary.media.forEach { use($0, in: unit.title) }
            use(unit.audio, in: unit.title)
            unit.groups.forEach { use($0.image, in: unit.title) }
            var sentences = Set(unit.passage?.paragraphs.flatMap { $0.sentences.compactMap(\.index) } ?? [])
            if unit.subject == .listening {
                use(PackPath.transcript(unit.id), in: unit.title)
                sentences = Set(try await reader.transcript(unit.id).sentences.map(\.index))
            }
            for question in unit.questions {
                if question.answers.isEmpty { problems.append("\(unit.title) 第 \(question.number) 题没有答案") }
                if let range = question.evidenceRange, !sentences.contains(range.lowerBound) || !sentences.contains(range.upperBound) {
                    problems.append("\(unit.title) 第 \(question.number) 题原句位置无效")
                }
                if let paragraph = question.paragraph, unit.passage?.paragraphs.indices.contains(paragraph) != true {
                    problems.append("\(unit.title) 第 \(question.number) 题段落位置无效")
                }
            }
            // Grading the correct answers must give full marks.
            let key = Dictionary(uniqueKeysWithValues: unit.questions.map { ($0.number, $0.answers.first ?? "") })
            let grade = Grader.grade(unit.groups, responses: key)
            if grade.correct != unit.questions.count { problems.append("\(unit.title) 用标准答案判分只得 \(grade.correct)/\(unit.questions.count)") }
        }
        for item in catalog.writing { use(PackPath.writing(item.id), in: "目录"); use(try await reader.writing(item.id).image, in: item.title) }
        for item in catalog.spelling {
            use(PackPath.spelling(item.id), in: "目录")
            for word in try await reader.spelling(item.id).items { use(word.wordAudio, in: item.title); use(word.sentenceAudio, in: item.title) }
        }
        for item in catalog.recall { use(PackPath.recall(item.id), in: "目录"); _ = try await reader.recall(item.id) }
        let known = Set(catalog.exams.map(\.id) + catalog.writing.map(\.id))
        for album in catalog.albums where !known.isSuperset(of: album.unitIDs) { problems.append("合集 \(album.title) 引用了不存在的单元") }
        for entry in entries where !used.contains(entry.path) { problems.append("\(entry.path) 没有被任何内容引用") }
        if questions != reader.manifest.counts.questions { problems.append("题目数 \(questions) 与 manifest 不符") }

        guard problems.isEmpty else { throw UsageError(message: "校验未通过，\(problems.count) 个问题：\n" + problems.prefix(30).joined(separator: "\n")) }
        print("校验通过：\(entries.count) 个条目，\(questions) 道题")
    }
}
