import Foundation

/// An open pack only holds the index and manifest; everything else is read on demand.
public final class PackReader: Sendable {
    public let source: any PackSource
    public let header: PackHeader
    public let index: PackIndex
    public let manifest: PackManifest

    public init(source: any PackSource) async throws {
        self.source = source
        header = try PackHeader(parsing: try await source.read(0..<UInt64(PackHeader.size)))
        let length = try await source.length()
        guard length == header.fileLength else { throw PackError.corrupted("the file length is wrong, so the download may be incomplete") }
        let raw = try await source.read(header.indexOffset..<(header.indexOffset + header.indexLength))
        index = try PackIndex(parsing: raw, header: header)
        guard let entry = index[PackPath.manifest] else { throw PackError.entryNotFound(PackPath.manifest) }
        manifest = try Self.decode(PackManifest.self, from: try await source.load(entry), path: entry.path)
    }

    public convenience init(contentsOf url: URL) async throws {
        try await self.init(source: try FilePackSource(url: url))
    }

    public func entry(at path: String) throws -> PackEntry {
        guard let entry = index[path] else { throw PackError.entryNotFound(path) }
        return entry
    }

    /// Returns content that passed its CRC check.
    public func data(at path: String) async throws -> Data {
        try await source.load(try entry(at: path))
    }

    public func decode<T: Decodable>(_ type: T.Type, at path: String) async throws -> T {
        try Self.decode(type, from: try await data(at: path), path: path)
    }

    private static func decode<T: Decodable>(_ type: T.Type, from data: Data, path: String) throws -> T {
        do { return try JSONDecoder().decode(type, from: data) } catch { throw PackError.corrupted("can’t parse \(path)") }
    }
}

extension PackReader {
    public func catalog() async throws -> Catalog { try await decode(Catalog.self, at: PackPath.catalog) }
    public func exam(_ id: String) async throws -> ExamUnit { try await decode(ExamUnit.self, at: PackPath.exam(id)) }
    public func transcript(_ id: String) async throws -> Transcript { try await decode(Transcript.self, at: PackPath.transcript(id)) }
    public func writing(_ id: String) async throws -> WritingTask { try await decode(WritingTask.self, at: PackPath.writing(id)) }
    public func spelling(_ id: String) async throws -> SpellingSet { try await decode(SpellingSet.self, at: PackPath.spelling(id)) }
    public func recall(_ id: String) async throws -> RecallDocument { try await decode(RecallDocument.self, at: PackPath.recall(id)) }
}

/// Fixed paths inside the pack.
public enum PackPath {
    public static let manifest = "manifest.json"
    public static let catalog = "catalog.json"
    public static func exam(_ id: String) -> String { "units/\(id).json" }
    public static func transcript(_ id: String) -> String { "transcripts/\(id).json" }
    public static func writing(_ id: String) -> String { "writing/\(id).json" }
    public static func spelling(_ id: String) -> String { "spelling/\(id).json" }
    public static func recall(_ id: String) -> String { "recall/\(id).json" }
}
