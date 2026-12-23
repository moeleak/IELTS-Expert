import Foundation
import IELTSPackKit
import Observation

/// An open question pack and its catalog.
struct LibraryContent {
    let reader: PackReader
    let catalog: Catalog
    let exams: [String: ExamSummary]
    let writing: [String: WritingSummary]

    var packID: String { reader.manifest.packID }
    var remote: RemotePackSource? { reader.source as? RemotePackSource }

    init(reader: PackReader) async throws {
        self.reader = reader
        catalog = try await reader.catalog()
        exams = Dictionary(uniqueKeysWithValues: catalog.exams.map { ($0.id, $0) })
        writing = Dictionary(uniqueKeysWithValues: catalog.writing.map { ($0.id, $0) })
    }
}

/// Decides where the question pack is opened from and handles downloads.
///
/// The offline edition always uses its built-in pack. In the standard edition the user chooses a file on this Mac or the online pack, whose address is part of the app.
@Observable
final class LibraryModel {
    enum Phase {
        case opening
        /// Nothing has been chosen yet; only without a built-in pack.
        case choosing
        case failed(String)
        case ready(LibraryContent)
    }

    enum FullDownload: Equatable {
        case idle
        case running(DownloadProgress)
        case paused(message: String?)
    }

    private(set) var phase: Phase = .opening
    private(set) var fullDownload: FullDownload = .idle
    /// Units of the online pack whose content is entirely on this Mac.
    private(set) var downloadedUnits: Set<String> = []
    private(set) var downloadedBytes: UInt64 = 0
    private(set) var missingBytes: UInt64 = 0

    /// Nil in the offline edition, and when the app was built without the address of a bucket.
    let online: PackLibrary?
    private let bundled: URL?
    private let defaults: UserDefaults
    private var downloadTask: Task<Void, Never>?

    var content: LibraryContent? { if case .ready(let content) = phase { content } else { nil } }
    /// The version to compare with the bucket; nil unless the online pack is open.
    var onlinePackVersion: String? { usesOnlinePack ? content?.reader.manifest.contentVersion : nil }
    /// True only while reading from the bucket with content still missing.
    var isStreaming: Bool { content?.remote != nil && missingBytes > 0 }
    var canChoosePack: Bool { bundled == nil }
    /// The file chosen by the user; nil when using the online pack.
    private(set) var customPack: URL?
    private(set) var usesOnlinePack: Bool
    var isChoosingPack = false
    var alert: String?

    private static let customPackKey = "CustomPack"
    private static let onlinePackKey = "UsesOnlinePack"

    init(bundled: URL? = AppConfiguration.bundledPack, online: PackLibrary? = AppConfiguration.onlinePack, defaults: UserDefaults = .standard) {
        self.bundled = bundled
        self.defaults = defaults
        // Both editions share their settings, so ignore what was chosen in the other one.
        self.online = bundled == nil ? online : nil
        let customPack = bundled == nil ? Self.savedCustomPack(in: defaults) : nil
        self.customPack = customPack
        usesOnlinePack = bundled == nil && customPack == nil && online != nil && defaults.bool(forKey: Self.onlinePackKey)
    }

    // MARK: Opening

    func open() async {
        phase = .opening
        do {
            if let bundled {
                try await show(PackReader(contentsOf: bundled))
            } else if let customPack {
                guard FileManager.default.fileExists(atPath: customPack.path) else {
                    phase = .failed(String(localized: "“\(customPack.lastPathComponent)” was moved or deleted, or its disk is not connected."))
                    return
                }
                try await show(PackReader(contentsOf: customPack))
            } else if let online, usesOnlinePack {
                try await show(online.open())
            } else {
                phase = .choosing
            }
        } catch {
            phase = .failed(error.localizedDescription)
        }
    }

    func openCustomPack(_ url: URL) async {
        guard canChoosePack else {
            alert = String(localized: "The offline edition always uses its built-in question pack.")
            return
        }
        do {
            let reader = try await PackReader(contentsOf: url)
            try await show(reader)
            customPack = url
            usesOnlinePack = false
            defaults.set(try? url.bookmarkData(), forKey: Self.customPackKey)
            defaults.removeObject(forKey: Self.onlinePackKey)
        } catch {
            // The pack in use is not affected.
            alert = String(localized: "Can’t open “\(url.lastPathComponent)”: \(error.localizedDescription)")
        }
    }

    func openOnlinePack() async {
        guard online != nil else { return }
        customPack = nil
        usesOnlinePack = true
        defaults.removeObject(forKey: Self.customPackKey)
        defaults.set(true, forKey: Self.onlinePackKey)
        await open()
    }

    func install(_ release: PackRelease) async throws {
        guard let online else { return }
        pauseFullDownload()
        try await show(online.install(release))
    }

    private func show(_ reader: PackReader) async throws {
        let content = try await LibraryContent(reader: reader)
        phase = .ready(content)
        fullDownload = .idle
        await refreshDownloads()
    }

    private static func savedCustomPack(in defaults: UserDefaults) -> URL? {
        #if DEBUG
        if let path = defaults.string(forKey: "PackPath") { return URL(fileURLWithPath: path) }
        #endif
        guard let data = defaults.data(forKey: customPackKey) else { return nil }
        var stale = false
        return try? URL(resolvingBookmarkData: data, bookmarkDataIsStale: &stale)
    }

    // MARK: Downloading

    /// Fetches the content of the online pack first; returns immediately for a pack on this Mac.
    func prepare(_ paths: [String], progress: @escaping @Sendable (DownloadProgress) -> Void) async throws {
        guard let remote = content?.remote else { return }
        try await remote.prepare(paths, progress: progress)
        await refreshDownloads()
    }

    func paths(forExam id: String) -> [String] {
        guard let summary = content?.exams[id] else { return [] }
        return [PackPath.exam(id)] + (summary.subject == .listening ? [PackPath.transcript(id)] : []) + summary.media
    }

    func startFullDownload() {
        guard let remote = content?.remote, downloadTask == nil else { return }
        if let free = freeSpace, free < missingBytes + (500 << 20) {
            fullDownload = .paused(message: String(localized: "Not enough disk space: \(missingBytes.formattedSize) left to download, \(free.formattedSize) available."))
            return
        }
        fullDownload = .running(DownloadProgress(received: 0, total: missingBytes))
        downloadTask = Task {
            do {
                try await remote.downloadAll { progress in
                    Task { @MainActor in
                        guard case .running(let shown) = self.fullDownload, progress.received > shown.received else { return }
                        self.fullDownload = .running(progress)
                    }
                }
                fullDownload = .idle
            } catch is CancellationError {
                fullDownload = .paused(message: nil)
            } catch {
                fullDownload = .paused(message: error.localizedDescription)
            }
            downloadTask = nil
            await refreshDownloads()
        }
    }

    func pauseFullDownload() { downloadTask?.cancel() }

    func clearDownloads() async {
        guard let online else { return }
        pauseFullDownload()
        await downloadTask?.value
        await online.clear()
        await open()
    }

    private var freeSpace: UInt64? {
        let values = try? AppConfiguration.supportDirectory.resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey])
        return values?.volumeAvailableCapacityForImportantUsage.map { UInt64(max(0, $0)) }
    }

    private func refreshDownloads() async {
        guard let content, let remote = content.remote else {
            downloadedUnits = []
            missingBytes = 0
            return
        }
        let groups = Dictionary(uniqueKeysWithValues: content.catalog.exams.map { ($0.id, paths(forExam: $0.id)) })
        downloadedUnits = await remote.available(among: groups)
        downloadedBytes = await remote.downloadedBytes
        missingBytes = await remote.missingBytes
    }
}

extension UInt64 {
    var formattedSize: String { Int64(clamping: self).formatted(.byteCount(style: .file)) }
}
