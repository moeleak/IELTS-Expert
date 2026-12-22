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

/// Decides where the question pack is opened from and handles downloads for the online edition.
@Observable
final class LibraryModel {
    enum Phase {
        case opening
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
    /// Units whose content is entirely on this Mac, in the online edition.
    private(set) var downloadedUnits: Set<String> = []
    private(set) var downloadedBytes: UInt64 = 0
    private(set) var missingBytes: UInt64 = 0

    let online: PackLibrary?
    private var downloadTask: Task<Void, Never>?

    var content: LibraryContent? { if case .ready(let content) = phase { content } else { nil } }
    /// True only while reading from the bucket with content still missing.
    var isStreaming: Bool { content?.remote != nil && missingBytes > 0 }
    /// A local pack opened by the user; it takes precedence over the bundled or online pack.
    private(set) var customPack: URL?
    var isChoosingPack = false
    var alert: String?

    init() {
        online = AppConfiguration.isOfflineEdition ? nil : AppConfiguration.packBaseURL.map {
            PackLibrary(base: $0, directory: AppConfiguration.packDirectory, appVersion: AppConfiguration.version)
        }
        customPack = Self.savedCustomPack()
    }

    // MARK: Opening

    func open() async {
        phase = .opening
        do {
            if let customPack, FileManager.default.fileExists(atPath: customPack.path) {
                try await show(PackReader(contentsOf: customPack))
            } else if let bundled = AppConfiguration.bundledPack {
                try await show(PackReader(contentsOf: bundled))
            } else if let online {
                try await show(online.open())
            } else {
                phase = .failed(String(localized: "No question pack is available. Choose File → Open Question Pack… and select an .ieltspack file."))
            }
        } catch {
            phase = .failed(error.localizedDescription)
        }
    }

    func openCustomPack(_ url: URL) async {
        do {
            let reader = try await PackReader(contentsOf: url)
            try await show(reader)
            customPack = url
            UserDefaults.standard.set(try? url.bookmarkData(), forKey: "CustomPack")
        } catch {
            // The pack in use is not affected.
            if content == nil { phase = .failed(error.localizedDescription) }
            alert = String(localized: "Can’t open “\(url.lastPathComponent)”: \(error.localizedDescription)")
        }
    }

    func useDefaultPack() async {
        customPack = nil
        UserDefaults.standard.removeObject(forKey: "CustomPack")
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

    private static func savedCustomPack() -> URL? {
        #if DEBUG
        if let path = UserDefaults.standard.string(forKey: "PackPath") { return URL(fileURLWithPath: path) }
        #endif
        guard let data = UserDefaults.standard.data(forKey: "CustomPack") else { return nil }
        var stale = false
        return try? URL(resolvingBookmarkData: data, bookmarkDataIsStale: &stale)
    }

    // MARK: Downloading

    /// The online edition fetches the content first; the offline edition returns immediately.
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
