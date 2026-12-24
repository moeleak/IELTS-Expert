import Foundation
import Observation

/// Decides where the question pack is opened from and handles downloads.
///
/// The offline edition always uses its built-in pack. In the standard edition the user chooses a file on this Mac or the online pack, whose address is part of the app.
@Observable
public final class LibraryModel: Synced {
    public enum Phase: Equatable {
        case opening
        /// Nothing has been chosen yet; only without a built-in pack.
        case choosing
        case failed(String)
        case ready(LibraryContent)
    }

    @ObservationIgnored public let core: CoreLibraryModel
    @ObservationIgnored public let canChoosePack: Bool
    /// False in the offline edition, and when the app was built without the address of a bucket.
    @ObservationIgnored public let hasOnlinePack: Bool

    public private(set) var phase: Phase = .opening
    public private(set) var fullDownload: FullDownload = .idle
    public private(set) var downloadedBytes: UInt64 = 0
    public private(set) var missingBytes: UInt64 = 0
    /// True only while reading from the bucket with content still missing.
    public private(set) var isStreaming = false
    /// The file chosen by the user; nil when using the online pack.
    public private(set) var customPack: URL?
    public private(set) var usesOnlinePack = false
    /// A new version of the online pack is being prepared.
    public private(set) var isInstalling = false
    public var isChoosingPack = false
    /// A message for the user. Set it to nil once it was seen.
    public var alert: String?
    /// Changes when other units are entirely on this Mac.
    private var downloads: UInt64 = 0

    @ObservationIgnored private var revision: UInt64?
    @ObservationIgnored private var contentRevision: UInt64?
    @ObservationIgnored private var list = Cache<ListKey, LibraryList>()

    private struct ListKey: Equatable {
        let section: SidebarSection
        let content: LibraryContent
        let packID: String
        let records: [UInt64]
        let downloads: UInt64
    }

    public init(configuration: AppConfiguration, fetcher: HttpFetcher, preferences: any Preferences, disk: any DiskSpace) {
        let relay = ChangeRelay()
        core = CoreLibraryModel(configuration: configuration, fetcher: fetcher, preferences: preferences, disk: disk, observer: relay)
        canChoosePack = core.canChoosePack()
        hasOnlinePack = core.hasOnlinePack()
        relay.target = self
        sync()
    }

    /// The open question pack.
    public var content: LibraryContent? { if case .ready(let content) = phase { content } else { nil } }

    // MARK: Opening

    /// Opens what the user has chosen, for the first time or again.
    public func open() async {
        await core.open()
        sync()
    }

    /// The pack in use stays open when the file can't be used; the reason is in `alert`.
    public func openCustomPack(_ url: URL) async {
        let message = await core.openCustomPack(file: url.path)
        sync()
        if let message { alert = message }
    }

    public func openOnlinePack() async {
        await core.openOnlinePack()
        sync()
    }

    /// Changes to a new version of the online pack. The version in use stays open meanwhile, and also if this fails.
    ///
    /// Returns whether the new version is in use now. It isn't when the user has chosen another pack in the meantime.
    @discardableResult
    public func install(_ release: PackRelease) async throws -> Bool {
        defer { sync() }
        return try await core.install(release: release)
    }

    // MARK: Lists

    /// The rows of a section. The content is that of the page, which may be older than the one that is open now.
    public func rows(of section: SidebarSection, in content: LibraryContent, store: RecordStore) -> LibraryList {
        let database = store.database
        let key = ListKey(section: section, content: content, packID: store.packID, records: [database.attempts, database.essays, database.spelling], downloads: downloads)
        if let value = list.value, list.key == key { return value }
        let value = LibraryList(core.rows(section: section, content: content.core, store: store.core))
        list = Cache(key: key, value: value)
        database.lookForFailures()
        return value
    }

    // MARK: Downloading

    /// Fetches the content of the online pack first; returns immediately for a pack on this Mac.
    public func prepare(_ paths: [String], progress: @escaping @MainActor (DownloadProgress) -> Void = { _ in }) async throws {
        defer { sync() }
        try await cancellable { try await core.prepare(paths: paths, progress: ProgressRelay(progress), cancellation: $0) }
    }

    /// Downloads the rest of the pack in the background.
    public func startFullDownload() {
        core.startFullDownload()
        sync()
    }

    public func pauseFullDownload() {
        core.pauseFullDownload()
        sync()
    }

    /// Deletes everything that was downloaded and opens the online pack again.
    public func clearDownloads() async {
        await core.clearDownloads()
        sync()
    }

    /// Ends downloads and closes the question pack at the end of the app.
    public func close() {
        core.close()
        sync()
    }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.fullDownload, to: state.fullDownload)
        update(\.downloadedBytes, to: state.downloadedBytes)
        update(\.missingBytes, to: state.missingBytes)
        update(\.isStreaming, to: state.isStreaming)
        update(\.customPack, to: state.customPack.map { URL(fileURLWithPath: $0) })
        update(\.usesOnlinePack, to: state.usesOnlinePack)
        update(\.isInstalling, to: state.isInstalling)
        update(\.downloads, to: state.downloadsRevision)
        update(\.phase, to: phase(of: state))
    }

    private func phase(of state: LibraryState) -> Phase {
        switch state.phase {
        case .opening: return .opening
        case .choosing: return .choosing
        case .failed(let message): return .failed(message)
        case .ready:
            if case .ready(let content) = phase, contentRevision == state.contentRevision { return .ready(content) }
            // It has already changed again when there is none. Then the library sends another notice.
            guard let content = core.content() else { return .opening }
            contentRevision = state.contentRevision
            return .ready(LibraryContent(content))
        }
    }
}

/// The rows of a section of the sidebar at one moment.
public final class LibraryList {
    public let rows: [LibraryRow]
    /// What the filters offer.
    public let choices: FilterChoices
    public let hasMisspelledWords: Bool
    private let core: LibraryRows

    init(_ core: LibraryRows) {
        self.core = core
        rows = core.rows()
        choices = core.choices()
        hasMisspelledWords = core.hasMisspelledWords()
    }

    /// Rows that are equal in the first order follow the next one.
    public func rows(filter: LibraryFilter, orders: [LibraryOrder]) -> [LibraryRow] { core.arrangedByAll(filter: filter, orders: orders).map { rows[$0] } }
}
