import Foundation
import IELTSCore

/// What the library has to know from this app before anything is shown.
extension AppConfiguration {
    /// The library names things, such as the progress of an exercise, in the language that macOS chose for the app.
    static func setLibraryLanguage() { setLanguage(language: closestLanguage(preferred: Bundle.main.preferredLocalizations)) }

    static var library: IELTSCore.AppConfiguration {
        var configuration = IELTSCore.AppConfiguration(
            version: version, folder: supportDirectory.path, bundledPack: bundledPack?.path,
            packAddress: Bundle.main.object(forInfoDictionaryKey: "PackBaseURL") as? String, repository: Bundle.main.object(forInfoDictionaryKey: "GitHubRepository") as? String)
        #if DEBUG
        configuration.testPackAddress = UserDefaults.standard.string(forKey: "PackBaseURL")
        configuration.testReleaseAddress = UserDefaults.standard.string(forKey: "ReleaseEndpoint")
        #endif
        return configuration
    }
}

/// The settings that the library reads, under the names that every version of the app has used.
nonisolated final class SavedPreferences: Preferences, @unchecked Sendable {
    /// Also for the switch in the settings.
    static let checksForUpdatesKey = "AutomaticUpdateChecks"
    private static let customPackKey = "CustomPack"
    private static let onlinePackKey = "UsesOnlinePack"
    private static let skippedVersionKey = "SkippedAppVersion"

    private let defaults: UserDefaults

    init(_ defaults: UserDefaults = .standard) { self.defaults = defaults }

    /// Saved as a bookmark, which still finds the file after it was moved or renamed.
    func customPack() -> String? {
        #if DEBUG
        if let path = defaults.string(forKey: "PackPath") { return path }
        #endif
        guard let bookmark = defaults.data(forKey: Self.customPackKey) else { return nil }
        var isStale = false
        return try? URL(resolvingBookmarkData: bookmark, bookmarkDataIsStale: &isStale).path
    }

    func setCustomPack(path: String?) { defaults.set(path.flatMap { try? URL(filePath: $0).bookmarkData() }, forKey: Self.customPackKey) }

    func usesOnlinePack() -> Bool { defaults.bool(forKey: Self.onlinePackKey) }
    func setUsesOnlinePack(value: Bool) { if value { defaults.set(true, forKey: Self.onlinePackKey) } else { defaults.removeObject(forKey: Self.onlinePackKey) } }
    func checksForUpdates() -> Bool { defaults.object(forKey: Self.checksForUpdatesKey) == nil || defaults.bool(forKey: Self.checksForUpdatesKey) }
    func skippedVersion() -> String? { defaults.string(forKey: Self.skippedVersionKey) }
    func setSkippedVersion(version: String?) { defaults.set(version, forKey: Self.skippedVersionKey) }
}

/// Includes what macOS can delete when it needs room, like the Finder does.
nonisolated final class SystemDiskSpace: DiskSpace {
    func available(folder: String) -> UInt64? {
        // A folder that will be created later is on the disk of the one around it.
        var folder = URL(filePath: folder, directoryHint: .isDirectory).standardizedFileURL
        while !FileManager.default.fileExists(atPath: folder.path), folder.path != "/" { folder.deleteLastPathComponent() }
        guard let values = try? folder.resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey, .volumeAvailableCapacityKey]) else { return nil }
        // Only the file system of macOS knows the first number; others say 0.
        if let bytes = values.volumeAvailableCapacityForImportantUsage, bytes > 0 { return UInt64(bytes) }
        return values.volumeAvailableCapacity.map { UInt64(max(0, $0)) }
    }
}
