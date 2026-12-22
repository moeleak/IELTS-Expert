import Foundation

/// Manages the packs of the online edition: which version to open, checking for updates, and removing old caches.
public actor PackLibrary {
    private static let activeFile = "active.json"

    public nonisolated let directory: URL
    private let base: URL
    private let appVersion: String
    private let fetcher: any HTTPFetching

    public init(base: URL, directory: URL, appVersion: String, fetcher: any HTTPFetching = HTTPFetcher()) {
        self.base = base
        self.directory = directory
        self.appVersion = appVersion
        self.fetcher = fetcher
    }

    public func activeRelease() -> PackRelease? {
        guard let data = try? Data(contentsOf: directory.appendingPathComponent(Self.activeFile)) else { return nil }
        return try? JSONDecoder().decode(PackRelease.self, from: data)
    }

    public func latestRelease() async throws -> PackRelease {
        let data = try await fetcher.fetch(base.appendingPathComponent(PackRelease.fileName), limit: 64 << 10)
        guard let release = try? JSONDecoder().decode(PackRelease.self, from: data) else {
            throw PackError.corrupted("can’t parse \(PackRelease.fileName)")
        }
        _ = try release.url(in: base)
        return release
    }

    /// Needs no network when there is a cache; the first use opens the latest version.
    public func open() async throws -> PackReader {
        if let active = activeRelease() { return try await open(active) }
        return try await install(try await latestRelease())
    }

    /// Switches to a new version, copying unchanged content from the old cache. The old version stays usable if this fails.
    public func install(_ release: PackRelease) async throws -> PackReader {
        guard release.supports(appVersion: appVersion) else { throw PackError.appUpdateRequired(version: release.minimumAppVersion) }
        let previous = activeRelease()
        let reader = try await open(release)
        if let previous, previous.file != release.file, let remote = reader.source as? RemotePackSource,
           let old = try? LocalCache(name: previous.file, directory: directory) {
            try await remote.reuse(from: old)
        }
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys]
        try encoder.encode(release).write(to: directory.appendingPathComponent(Self.activeFile), options: .atomic)
        removeFiles(except: release.file)
        return reader
    }

    /// Deletes everything that was downloaded.
    public func clear() {
        removeFiles(except: nil)
        try? FileManager.default.removeItem(at: directory.appendingPathComponent(Self.activeFile))
    }

    private func open(_ release: PackRelease) async throws -> PackReader {
        let url = try release.url(in: base)
        let complete = directory.appendingPathComponent(release.file)
        if FileManager.default.fileExists(atPath: complete.path) { return try await PackReader(contentsOf: complete) }
        return try await PackReader(source: try await RemotePackSource.open(url: url, directory: directory, fetcher: fetcher))
    }

    private func removeFiles(except kept: String?) {
        let names = (try? FileManager.default.contentsOfDirectory(atPath: directory.path)) ?? []
        for name in names where name.contains(".ieltspack") {
            if let kept, name == kept || name == kept + RemotePackSource.partialSuffix || name == kept + RemotePackSource.ledgerSuffix { continue }
            try? FileManager.default.removeItem(at: directory.appendingPathComponent(name))
        }
    }
}
