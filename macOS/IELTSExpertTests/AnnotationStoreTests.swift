import Foundation
import IELTSPackKit
import SwiftData
import Testing
@testable import IELTSExpert

/// The annotation model of version 1.0, which only recorded passage paragraphs.
private enum FirstVersion {
    @Model
    final class Annotation {
        var packID: String
        var unitID: String
        var paragraph: Int
        var location: Int
        var length: Int
        var note: String?
        var createdAt: Date

        init(paragraph: Int, note: String?) {
            packID = "pack"
            unitID = "unit"
            self.paragraph = paragraph
            location = 4
            length = 6
            self.note = note
            createdAt = .now
        }
    }
}

@MainActor @Suite struct AnnotationStoreTests {
    @Test func annotationsFromFirstVersionAreKept() throws {
        let directory = URL.temporaryDirectory.appending(path: UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: directory) }
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        do {
            let old = try ModelContainer(
                for: Attempt.self, Mistake.self, FirstVersion.Annotation.self, Essay.self, SpellingRecord.self,
                configurations: ModelConfiguration(url: directory.appending(path: "Records.store")))
            old.mainContext.insert(FirstVersion.Annotation(paragraph: 2, note: "Old note"))
            try old.mainContext.save()
        }
        let container = try RecordStore.makeContainer(directory: directory)
        let annotation = try #require(try container.mainContext.fetch(FetchDescriptor<IELTSExpert.Annotation>()).first)
        #expect(annotation.note == "Old note")
        #expect(annotation.key == IELTSExpert.Annotation.key(paragraph: 2))
        #expect(annotation.range == NSRange(location: 4, length: 6))
    }

    @Test func highlightsMergeOnlyWithinTheSameText() throws {
        let container = try RecordStore.makeInMemoryContainer()
        let store = RecordStore(context: container.mainContext, packID: "pack")
        let content = TextContent("The road was built by the council.")
        store.annotate(unitID: "unit", anchor: "q1/prompt", range: NSRange(location: 4, length: 8), in: content, note: nil)
        store.annotate(unitID: "unit", anchor: "q2/prompt", range: NSRange(location: 4, length: 8), in: content, note: nil)
        let merged = store.annotate(unitID: "unit", anchor: "q1/prompt", range: NSRange(location: 9, length: 9), in: content, note: nil)
        #expect(merged.quote == "road was built")
        #expect(try container.mainContext.fetchCount(FetchDescriptor<IELTSExpert.Annotation>()) == 2)
    }
}
