import Foundation
import IELTSPackKit

/// Reads the whole data/ directory into content that can be written to a pack.
struct Importer {
    struct Output {
        var exams: [ExamUnit] = []
        var transcripts: [(id: String, transcript: Transcript)] = []
        var writing: [WritingTask] = []
        var spelling: [SpellingSet] = []
        var recall: [RecallDocument] = []
        var catalog: Catalog
        var media: [String: String] = [:]
        var report = ImportReport()
    }

    let root: URL

    func run() async throws -> Output {
        let index = try load(RawIndex.self, "catalog/units_index.json")
        let units = Dictionary(index.units.map { ($0.unitId, $0) }, uniquingKeysWith: { first, _ in first })
        var report = ImportReport()
        var media: [String: String] = [:]

        // Collections and average accuracy
        var albums: [Album] = []
        var accuracy: [String: Double] = [:]
        for raw in try load(RawResponse<RawList<RawAlbum>>.self, "catalog/albums.json").data.list {
            let list = try load(RawResponse<RawList<RawAlbumUnit>>.self, "catalog/albums/\(raw.id).json").data.list
            guard let subject = raw.channel.flatMap(Subject.init) else { throw ImportError.unexpected("collection \(raw.title) has an unknown subject") }
            albums.append(Album(id: raw.id, title: raw.title, subject: subject, unitIDs: list.compactMap { $0.unitId ?? $0.id }))
            for unit in list { if let id = unit.unitId ?? unit.id { accuracy[id] = unit.averageAccuracy } }
        }
        for raw in try load(RawResponse<RawList<RawAlbum>>.self, "writing/albums.json").data.list {
            let list = try load(RawResponse<RawList<RawAlbumUnit>>.self, "writing/albums/\(raw.id).json").data.list
            albums.append(Album(id: raw.id, title: raw.title, subject: .writing, unitIDs: list.compactMap { $0.unitId ?? $0.id }))
        }
        var rank: [String: Int] = [:]
        for id in albums.flatMap(\.unitIDs) where rank[id] == nil { rank[id] = rank.count }
        func ordered(_ a: String, _ b: String) -> Bool { (rank[a] ?? .max, a) < (rank[b] ?? .max, b) }

        // Listening and reading
        let converted = try await convertExams(units: units)
        for result in converted {
            report.merge(result.report)
            media.merge(result.media) { first, _ in first }
        }
        let exams = converted.map(\.unit).sorted { ordered($0.id, $1.id) }
        let transcripts = converted.compactMap { result in result.transcript.map { (result.unit.id, $0) } }.sorted { $0.0 < $1.0 }

        // Writing
        let writing = try files("writing/units", "json").map { file -> WritingTask in
            let raw = try load(RawResponse<RawWriting>.self, file).data
            let (task, imageSource) = try Self.writing(raw)
            if let imageSource { media[imageSource.path] = imageSource.source }
            return task
        }.sorted { ordered($0.id, $1.id) }

        // Spelling
        let spelling = try files("spelling", "json").map { file -> SpellingSet in
            let raw = try load(RawResponse<RawSpelling>.self, file).data
            func audio(_ url: String?) throws -> String? {
                guard let url, !url.isEmpty else { return nil }
                let resolved = try MediaPath.resolve(url)
                media[resolved.path] = resolved.source
                return resolved.path
            }
            return SpellingSet(
                id: raw.unitId, title: Self.withoutRecallSuffix(raw.unitTitle), titleZh: raw.unitTitleZh, part: Self.partNumber(raw.partNo),
                items: try raw.items.map {
                    .init(id: $0.questionId, number: $0.number, prefix: $0.promptPrefix ?? "", suffix: $0.promptSuffix ?? "",
                          answers: ([$0.answerWord] + ($0.acceptedAnswers ?? [])).removingDuplicates(),
                          meaning: $0.answerGlossZh, translation: $0.translationZh,
                          wordAudio: try audio($0.answerAudioUrl), sentenceAudio: try audio($0.sentenceAudioUrl))
                })
        }.sorted { ($0.part ?? 0, $0.title, $0.id) < ($1.part ?? 0, $1.title, $1.id) }

        // Recall
        let recall = try files("memory_links/docs", "txt").map { file -> RecallDocument in
            let id = ((file as NSString).lastPathComponent as NSString).deletingPathExtension
            guard let unit = units[id], let subject = Subject(rawValue: unit.channel) else { throw ImportError.unexpected("recall document \(id) is not in the catalog") }
            let sections = RecallParser.parse(try String(contentsOf: root.appendingPathComponent(file), encoding: .utf8))
            if sections.isEmpty { report.problems.append("recall document \(unit.title) (\(id)): no content") }
            return RecallDocument(id: id, subject: subject, title: Self.withoutRecallSuffix(unit.title), titleZh: unit.titleZh, part: Self.partNumber(unit.parts.first?.partNo), sections: sections)
        }.sorted { ($0.subject.rawValue, $0.part ?? 0, $0.title, $0.id) < ($1.subject.rawValue, $1.part ?? 0, $1.title, $1.id) }

        // Opening and closing audio of mock exams
        var guidance: [String: String] = [:]
        for clip in try load(RawResponse<RawGuidance>.self, "guidance/guidance_audios.json").data.clips {
            let resolved = try MediaPath.resolve(clip.relKey)
            media[resolved.path] = resolved.source
            guidance[clip.slotKey] = resolved.path
        }

        // Units in the catalog that aren't included
        let included = Set(exams.map(\.id) + spelling.map(\.id) + recall.map(\.id))
        for unit in index.units where !included.contains(unit.unitId) { report.skipped.append("\(unit.title) (\(unit.unitId))") }
        let known = included.union(writing.map(\.id))
        for album in albums where !known.isSuperset(of: album.unitIDs) { report.problems.append("Collection \(album.title) refers to a unit that doesn’t exist") }

        let catalog = Catalog(
            albums: albums,
            exams: exams.map { unit in
                ExamSummary(
                    id: unit.id, subject: unit.subject, title: unit.title, titleZh: unit.titleZh, part: unit.part, questionCount: unit.questions.count,
                    kinds: QuestionKind.allCases.filter { kind in unit.groups.contains { $0.kind == kind } }, averageAccuracy: accuracy[unit.id],
                    media: [unit.audio].compactMap(\.self) + unit.groups.compactMap(\.image))
            },
            writing: writing.map { .init(id: $0.id, title: $0.title, titleZh: $0.titleZh, task: $0.task, category: $0.category, topic: $0.topic) },
            spelling: spelling.map { .init(id: $0.id, subject: .listening, title: $0.title, titleZh: $0.titleZh, part: $0.part, itemCount: $0.items.count) },
            recall: recall.map { .init(id: $0.id, subject: $0.subject, title: $0.title, titleZh: $0.titleZh, part: $0.part, itemCount: $0.sections.reduce(0) { $0 + $1.entries.count }) },
            introAudio: guidance["unit_intro"], outroAudio: guidance["unit_outro"])
        return Output(exams: exams, transcripts: transcripts, writing: writing, spelling: spelling, recall: recall, catalog: catalog, media: media, report: report)
    }

    // MARK: Sections

    private func convertExams(units: [String: RawIndex.Unit]) async throws -> [ExamConverter.Result] {
        let files = try files("exams/listening", "json") + files("exams/reading", "json")
        let workers = max(2, ProcessInfo.processInfo.activeProcessorCount)
        return try await withThrowingTaskGroup(of: [ExamConverter.Result].self) { group in
            for worker in 0..<workers {
                group.addTask {
                    try stride(from: worker, to: files.count, by: workers).map { i in
                        let raw = try load(RawResponse<RawExam>.self, files[i]).data
                        let answers = try load(RawAnswers.self, "answers/\(raw.id).json")
                        return try ExamConverter.convert(raw, answers: answers, titleZh: units[raw.id]?.titleZh)
                    }
                }
            }
            return try await group.reduce(into: []) { $0 += $1 }.sorted { $0.unit.id < $1.unit.id }
        }
    }

    private static func writing(_ raw: RawWriting) throws -> (WritingTask, (path: String, source: String)?) {
        guard raw.parts.count == 1, let part = raw.parts.first else { throw ImportError.unexpected("writing task \(raw.unit.title) has an unexpected structure") }
        let categories: [String: WritingTask.Category] = [
            "task1_data_chart": .dataChart, "task1_map": .map, "task1_process": .process, "task1_diagram": .diagram,
            "task2_opinion": .opinion, "task2_discussion": .discussion, "task2_report": .report, "task2_mixed": .mixed,
            "task2_comparison": .comparison, "task2_advantage_disadvantage": .advantageDisadvantage,
        ]
        guard let category = categories[part.writingTaskType] else { throw ImportError.unexpected("unknown writing type \(part.writingTaskType)") }
        let article = try JSONDecoder().decode(RawArticle.self, from: Data(part.articleJson.utf8))
        let task = part.writingTaskType.hasPrefix("task1") ? 1 : 2
        let image = try part.assets?.first.map { try MediaPath.resolve($0.relKey) }
        if task == 1, image == nil { throw ImportError.unexpected("Task 1 \(raw.unit.title) has no image") }
        return (WritingTask(
            id: raw.unit.id, title: raw.unit.title, titleZh: raw.unit.titleZh, task: task, category: category, topic: part.writingTopicType,
            prompt: article.segments.map { PassageBuilder.collapse($0.sentences.map(\.text).joined(separator: " ")) }.filter { !$0.isEmpty },
            image: image?.path), image)
    }

    private static func partNumber(_ text: String?) -> Int? { text?.split(separator: " ").last.flatMap { Int($0) } }

    private static func withoutRecallSuffix(_ title: String) -> String {
        title.replacing(/\s*-\s*Recall\s*$/, with: "").trimmingCharacters(in: .whitespaces)
    }

    // MARK: Files

    private func load<T: Decodable>(_ type: T.Type, _ path: String) throws -> T {
        do {
            return try JSONDecoder().decode(type, from: Data(contentsOf: root.appendingPathComponent(path)))
        } catch {
            throw ImportError.unexpected("can’t read \(path): \(error)")
        }
    }

    private func files(_ directory: String, _ ext: String) throws -> [String] {
        try FileManager.default.contentsOfDirectory(atPath: root.appendingPathComponent(directory).path)
            .filter { ($0 as NSString).pathExtension == ext }.sorted().map { "\(directory)/\($0)" }
    }
}

extension [String] {
    /// Keeps the order of first appearance.
    func removingDuplicates() -> [String] {
        var seen: Set<String> = []
        return filter { seen.insert($0).inserted }
    }
}
