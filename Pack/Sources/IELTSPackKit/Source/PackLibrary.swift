import Foundation

/// 在线版的题库管理：决定打开哪一版、检查更新、清理旧缓存。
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
            throw PackError.corrupted("无法解析 \(PackRelease.fileName)")
        }
        _ = try release.url(in: base)
        return release
    }

    /// 已有缓存时不需要联网；首次使用则打开最新版本。
    public func open() async throws -> PackReader {
        if let active = activeRelease() { return try await open(active) }
        return try await install(try await latestRelease())
    }

    /// 切换到新版本，未变化的内容直接从旧缓存复制。失败时旧版本保持可用。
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

    /// 删除全部已下载内容。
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
