import Foundation

enum AppConfiguration {
    static let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0"
    static let offlinePack = OfflinePack(
        embedded: Bundle.main.url(forResource: "IELTS-Expert", withExtension: "ieltspack"),
        isUpdate: Bundle.main.object(forInfoDictionaryKey: "IELTSOfflineUpdate") as? Bool == true,
        supportDirectory: supportDirectory)
    static var bundledPack: URL? { offlinePack.source }
    static var isOfflineEdition: Bool { bundledPack != nil }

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
}
