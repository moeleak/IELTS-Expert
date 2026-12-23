import Foundation
import IELTSPackKit
import Observation

/// Checks GitHub for new versions of the app, and the bucket for new versions of the online pack.
@Observable
final class UpdateModel {
    struct Configuration {
        var appVersion: String
        var isOfflineEdition: Bool
        var repository: String?
        var releaseEndpoint: URL?
        var packBaseURL: URL?
    }

    struct AppUpdate: Equatable, Identifiable {
        var version: String
        var notes: String
        /// The DMG of the standard edition. For the offline edition, whose DMG has several files, the page of the release.
        var installer: URL
        var id: String { version }
    }

    struct PackUpdate: Equatable {
        var release: PackRelease
        /// The new pack needs a newer app, which has to be updated first.
        var requiresAppUpdate: Bool
    }

    enum ManualResult: Equatable {
        case upToDate
        case found
        case failed(String)
    }

    private(set) var appUpdate: AppUpdate?
    private(set) var packUpdate: PackUpdate?
    private(set) var isChecking = false

    var checksAutomatically: Bool {
        didSet { defaults.set(checksAutomatically, forKey: Self.automaticKey) }
    }

    private static let automaticKey = "AutomaticUpdateChecks"
    private static let skippedKey = "SkippedAppVersion"
    private static let interval: Duration = .seconds(24 * 60 * 60)

    private let configuration: Configuration
    private let fetcher: any HTTPFetching
    private let packLibrary: PackLibrary?
    private let defaults: UserDefaults

    init(configuration: Configuration, packLibrary: PackLibrary?, fetcher: any HTTPFetching = HTTPFetcher(), defaults: UserDefaults = .standard) {
        self.configuration = configuration
        self.packLibrary = packLibrary
        self.fetcher = fetcher
        self.defaults = defaults
        checksAutomatically = defaults.object(forKey: Self.automaticKey) as? Bool ?? true
    }

    /// Checks once at launch and then every 24 hours. Failures don't bother the user.
    func runAutomaticChecks(installedPack: () -> String?) async {
        while !Task.isCancelled {
            if checksAutomatically { try? await check(installedPack: installedPack, includesSkipped: false) }
            do { try await Task.sleep(for: Self.interval) } catch { return }
        }
    }

    func checkManually(installedPack: String?) async -> ManualResult {
        do {
            try await check(installedPack: { installedPack }, includesSkipped: true)
            return appUpdate == nil && packUpdate == nil ? .upToDate : .found
        } catch {
            return .failed(Self.describe(error))
        }
    }

    func skip(_ update: AppUpdate) {
        defaults.set(update.version, forKey: Self.skippedKey)
        appUpdate = nil
    }

    func packInstalled() { packUpdate = nil }

    private func check(installedPack: () -> String?, includesSkipped: Bool) async throws {
        guard !isChecking else { return }
        isChecking = true
        defer { isChecking = false }
        let installed = installedPack()
        // The two checks are independent: if one fails, the result of the other still counts.
        let app = await Result { try await self.findAppUpdate() }
        let pack = await Result { try await self.findPackUpdate(installed: installed) }
        if case .success(let update) = app {
            let isSkipped = !includesSkipped && update != nil && update?.version == defaults.string(forKey: Self.skippedKey)
            appUpdate = isSkipped ? nil : update
        }
        // The user may have changed to another pack in the meantime.
        if case .success(let update) = pack { packUpdate = installedPack() == installed ? update : nil }
        _ = try app.get()
        _ = try pack.get()
    }

    private func findAppUpdate() async throws -> AppUpdate? {
        guard let repository = configuration.repository, let endpoint = configuration.releaseEndpoint else { return nil }
        let data: Data
        do {
            data = try await fetcher.fetch(endpoint, limit: 1 << 20)
        } catch PackError.http(status: 404) {
            return nil  // The repository has no published release yet
        } catch PackError.http(status: 403), PackError.http(status: 429) {
            throw UpdateError.rateLimited
        }
        guard let release = try? JSONDecoder().decode(AppRelease.self, from: data) else { throw UpdateError.invalidResponse }
        guard release.isNewer(than: configuration.appVersion), let version = SemanticVersion(release.tag) else { return nil }
        let installer = configuration.isOfflineEdition
            ? release.offlinePage(repository: repository)
            : release.standardInstaller(repository: repository)
        guard let installer else { throw UpdateError.missingInstaller(version.description) }
        return AppUpdate(version: version.description, notes: release.changes, installer: installer)
    }

    private func findPackUpdate(installed: String?) async throws -> PackUpdate? {
        guard let packLibrary, let installed else { return nil }
        let release = try await packLibrary.latestRelease()
        guard release.isNewer(than: installed) else { return nil }
        return PackUpdate(release: release, requiresAppUpdate: !release.supports(appVersion: configuration.appVersion))
    }

    private static func describe(_ error: any Error) -> String { error.localizedDescription }
}

nonisolated enum UpdateError: LocalizedError, Equatable {
    case rateLimited
    case invalidResponse
    case missingInstaller(String)

    var errorDescription: String? {
        switch self {
        case .rateLimited: String(localized: "GitHub is limiting requests right now. Try again later.")
        case .invalidResponse: String(localized: "GitHub returned an unexpected response.")
        case .missingInstaller(let version): String(localized: "Version \(version) is available, but no matching installer was found.")
        }
    }
}

extension Result where Failure == any Error {
    fileprivate init(_ body: () async throws -> Success) async {
        do { self = .success(try await body()) } catch { self = .failure(error) }
    }
}
