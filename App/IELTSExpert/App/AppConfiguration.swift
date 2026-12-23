import Foundation
import IELTSPackKit

enum AppConfiguration {
    static let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0"
    static let bundledPack = Bundle.main.url(forResource: "IELTS-Expert", withExtension: "ieltspack")

    /// The app is the offline edition when it contains a question pack; otherwise it is the standard edition. The program itself is identical.
    static var isOfflineEdition: Bool { bundledPack != nil }

    /// The bucket directory. Release builds only accept HTTPS.
    static let packBaseURL: URL? = {
        #if DEBUG
        if let override = UserDefaults.standard.string(forKey: "PackBaseURL").flatMap(URL.init) { return override }
        #endif
        guard let url = infoString("PackBaseURL").flatMap(URL.init), url.scheme == "https" else { return nil }
        return url
    }()

    static var onlinePack: PackLibrary? { packBaseURL.map { PackLibrary(base: $0, directory: packDirectory, appVersion: version) } }

    static let repository = infoString("GitHubRepository")

    /// The GitHub `releases/latest` endpoint. Debug builds can point it at a test server with `-ReleaseEndpoint`.
    static let releaseEndpoint: URL? = {
        #if DEBUG
        if let override = UserDefaults.standard.string(forKey: "ReleaseEndpoint").flatMap(URL.init) { return override }
        #endif
        return repository.flatMap { AppRelease.endpoint(repository: $0) }
    }()

    static let supportDirectory: URL = {
        #if DEBUG
        if let override = UserDefaults.standard.string(forKey: "SupportDirectory") { return URL(fileURLWithPath: override, isDirectory: true) }
        // Unit tests run inside the app and must not touch the real records.
        if ProcessInfo.processInfo.environment["XCTestConfigurationFilePath"] != nil {
            return FileManager.default.temporaryDirectory.appending(path: "IELTSExpertTests-\(ProcessInfo.processInfo.processIdentifier)", directoryHint: .isDirectory)
        }
        // Together with its own bundle identifier, this keeps a development build away from the records and settings of the installed app.
        let name = "IELTSExpert Debug"
        #else
        let name = "IELTSExpert"
        #endif
        return FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appending(path: name, directoryHint: .isDirectory)
    }()

    static var packDirectory: URL { supportDirectory.appending(path: "Packs", directoryHint: .isDirectory) }

    private static func infoString(_ key: String) -> String? {
        guard let value = Bundle.main.object(forInfoDictionaryKey: key) as? String, !value.isEmpty else { return nil }
        return value
    }
}
