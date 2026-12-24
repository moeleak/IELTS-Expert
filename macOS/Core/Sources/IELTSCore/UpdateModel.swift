import Observation

/// Checks GitHub for new versions of the app, and the bucket for new versions of the online pack.
@Observable
public final class UpdateModel: Synced {
    @ObservationIgnored public let core: CoreUpdateModel

    public private(set) var appUpdate: AppUpdate?
    public private(set) var packUpdate: PackUpdate?
    public private(set) var isChecking = false

    @ObservationIgnored private var revision: UInt64?

    public init(configuration: AppConfiguration, library: LibraryModel, fetcher: HttpFetcher, preferences: any Preferences) {
        let relay = ChangeRelay()
        core = CoreUpdateModel(configuration: configuration, library: library.core, fetcher: fetcher, preferences: preferences, observer: relay)
        relay.target = self
        sync()
    }

    /// Checks at once and then every 24 hours, unless the user turned it off. Failures don't bother the user. Call this once the question pack is open, whose version is needed.
    public func startAutomaticChecks() { core.startAutomaticChecks() }
    public func stopAutomaticChecks() { core.stopAutomaticChecks() }

    /// The check from the menu, which also finds a version that the user has skipped.
    public func check() async -> UpdateCheck {
        let result = await core.check()
        sync()
        return result
    }

    public func skip(_ update: AppUpdate) {
        core.skip(version: update.version)
        sync()
    }

    /// Call this after an installation, and when the user has opened another pack.
    public func packInstalled() {
        core.packInstalled()
        sync()
    }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.appUpdate, to: state.appUpdate)
        update(\.packUpdate, to: state.packUpdate)
        update(\.isChecking, to: state.isChecking)
    }
}
