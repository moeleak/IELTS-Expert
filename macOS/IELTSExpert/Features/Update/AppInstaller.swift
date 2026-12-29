import AppKit
import IELTSCore
import Observation
import Sparkle

/// The core library already checks GitHub and the online pack together. Sparkle only runs when
/// there is a release to install, so the two never schedule separate checks or repeat a skipped version.
@Observable
final class AppInstaller: NSObject, SPUUpdaterDelegate, SPUStandardUserDriverDelegate {
    // Sparkle also offers this preference in its update window.
    static let automaticKey = "SUAutomaticallyUpdate"

    private let navigator: Navigator
    private let library: LibraryModel
    private let updates: UpdateModel
    private var updater: SPUUpdater?
    private var installNow: (() -> Void)?
    private(set) var isBusy = false
    private(set) var failure: String?
    var isReady: Bool { installNow != nil }
    var canInstall: Bool { !isBusy && navigator.activity == nil && !library.isInstalling }

    init(navigator: Navigator, library: LibraryModel, updates: UpdateModel) {
        self.navigator = navigator
        self.library = library
        self.updates = updates
    }

    /// Only an explicit restart action can run a pending installation before the user quits.
    func restart() {
        if canInstall { installNow?() }
    }

    func install(automatically: Bool = false) {
        guard canInstall, !isReady, let update = updates.appUpdate else { return }
        #if DEBUG
        // Never replace a development build with the production app.
        if !automatically, let url = URL(string: update.installer) { NSWorkspace.shared.open(url) }
        #else
        isBusy = true
        failure = nil
        Task {
            do {
                let pack = AppConfiguration.offlinePack
                try await Task.detached(priority: .utility) { try pack.prepareForUpdate() }.value
                guard navigator.activity == nil, !library.isInstalling, updates.appUpdate?.version == update.version else {
                    isBusy = false
                    return
                }
                let updater = try start()
                if automatically {
                    guard SavedPreferences().checksForUpdates(), updater.automaticallyDownloadsUpdates else {
                        isBusy = false
                        return
                    }
                    updater.checkForUpdatesInBackground()
                } else {
                    updater.checkForUpdates()
                }
            } catch {
                isBusy = false
                failure = error.localizedDescription
                if !automatically { library.alert = error.localizedDescription }
            }
        }
        #endif
    }

    private func start() throws -> SPUUpdater {
        if let updater { return updater }
        let driver = SPUStandardUserDriver(hostBundle: .main, delegate: self)
        let updater = SPUUpdater(hostBundle: .main, applicationBundle: .main, userDriver: driver, delegate: self)
        try updater.start()
        self.updater = updater
        return updater
    }

    func feedURLString(for updater: SPUUpdater) -> String? {
        guard let feed = Bundle.main.object(forInfoDictionaryKey: "SUFeedURL") as? String else { return nil }
        if !AppConfiguration.isOfflineEdition { return feed }
        return URL(string: feed)?.deletingLastPathComponent().appending(path: "appcast-offline.xml").absoluteString
    }

    /// Both editions have the same bundle identifier. A valid feed for the other edition must not switch the installation.
    static func accepts(_ url: URL?, version: String, repository: String, offline: Bool) -> Bool {
        let file = offline ? "IELTS-Expert-Offline-Update-\(version).zip" : "IELTS-Expert-\(version).dmg"
        return url?.absoluteString == "https://github.com/\(repository)/releases/download/v\(version)/\(file)"
    }

    func updater(_ updater: SPUUpdater, shouldProceedWithUpdate item: SUAppcastItem, updateCheck: SPUUpdateCheck) throws {
        guard let repository = Bundle.main.object(forInfoDictionaryKey: "GitHubRepository") as? String,
              let version = updates.appUpdate?.version, item.displayVersionString == version,
              Self.accepts(item.fileURL, version: version, repository: repository, offline: AppConfiguration.isOfflineEdition) else {
            throw CocoaError(.fileReadCorruptFile)
        }
    }

    func updater(_ updater: SPUUpdater, userDidMake choice: SPUUserUpdateChoice, forUpdate item: SUAppcastItem, state: SPUUserUpdateState) {
        if choice == .skip, let update = updates.appUpdate, update.version == item.displayVersionString { updates.skip(update) }
    }

    func updater(_ updater: SPUUpdater, willInstallUpdateOnQuit item: SUAppcastItem, immediateInstallationBlock install: @escaping () -> Void) -> Bool {
        installNow = install
        isBusy = false
        return true
    }

    func updaterShouldRelaunchApplication(_ updater: SPUUpdater) -> Bool {
        navigator.activity == nil && !library.isInstalling
    }

    func updater(_ updater: SPUUpdater, didFinishUpdateCycleFor updateCheck: SPUUpdateCheck, error: Error?) {
        isBusy = false
        installNow = nil
        failure = error?.localizedDescription
    }

    // The sidebar is the only reminder for a scheduled update, even if the user has started a practice since the check.
    var supportsGentleScheduledUpdateReminders: Bool { true }

    func standardUserDriverShouldHandleShowingScheduledUpdate(_ update: SUAppcastItem, andInImmediateFocus immediateFocus: Bool) -> Bool {
        false
    }

    func standardUserDriverWillHandleShowingUpdate(_ handleShowingUpdate: Bool, forUpdate update: SUAppcastItem, state: SPUUserUpdateState) {
        if !handleShowingUpdate { isBusy = false }
    }
}
