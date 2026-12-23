import Foundation

/// An open question pack and its catalog.
public final class LibraryContent: Equatable {
    public let core: CoreLibraryContent
    public let packID: String
    public let manifest: PackManifest
    public let catalog: Catalog
    public let exams: [String: ExamSummary]
    public let writing: [String: WritingSummary]

    init(_ core: CoreLibraryContent) {
        self.core = core
        packID = core.packId()
        manifest = core.manifest()
        // A lot of data, so it is fetched once.
        catalog = core.catalog()
        exams = Dictionary(catalog.exams.map { ($0.id, $0) }) { first, _ in first }
        writing = Dictionary(catalog.writing.map { ($0.id, $0) }) { first, _ in first }
    }

    /// Opens a file by itself, without the settings and downloads of a `LibraryModel`.
    public convenience init(contentsOf file: URL) async throws { self.init(try await openContent(file: file.path)) }

    public static func == (a: LibraryContent, b: LibraryContent) -> Bool { a === b }

    /// What has to be downloaded before a listening or reading unit can be opened.
    public func paths(forExam id: String) -> [String] { core.paths(examId: id) }

    /// A picture or a sound.
    public func data(at path: String) async throws -> Data { try await cancellable { try await core.data(path: path, cancellation: $0) } }

    public func exam(_ id: String) async throws -> ExamUnit { try await cancellable { try await core.exam(id: id, cancellation: $0) } }
    public func transcript(_ id: String) async throws -> Transcript { try await cancellable { try await core.transcript(id: id, cancellation: $0) } }
    public func writing(_ id: String) async throws -> WritingTask { try await cancellable { try await core.writing(id: id, cancellation: $0) } }
    public func spelling(_ id: String) async throws -> SpellingSet { try await cancellable { try await core.spelling(id: id, cancellation: $0) } }
    public func recall(_ id: String) async throws -> RecallDocument { try await cancellable { try await core.recall(id: id, cancellation: $0) } }
}
