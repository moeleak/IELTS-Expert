import Foundation
import IELTSPackKit

enum AppConfiguration {
    static let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0"
    static let bundledPack = Bundle.main.url(forResource: "IELTS-Expert", withExtension: "ieltspack")

    /// 内置题库包即为离线版；程序本身完全相同。
    static var isOfflineEdition: Bool { bundledPack != nil }

    /// 存储桶目录。正式构建只接受 HTTPS。
    static let packBaseURL: URL? = {
        #if DEBUG
        if let override = UserDefaults.standard.string(forKey: "PackBaseURL").flatMap(URL.init) { return override }
        #endif
        guard let url = infoString("PackBaseURL").flatMap(URL.init), url.scheme == "https" else { return nil }
        return url
    }()

    static let repository = infoString("GitHubRepository")

    /// GitHub `releases/latest` 接口。调试时可用 `-ReleaseEndpoint` 指向测试服务器。
    static let releaseEndpoint: URL? = {
        #if DEBUG
        if let override = UserDefaults.standard.string(forKey: "ReleaseEndpoint").flatMap(URL.init) { return override }
        #endif
        return repository.flatMap { AppRelease.endpoint(repository: $0) }
    }()

    static let supportDirectory: URL = {
        #if DEBUG
        if let override = UserDefaults.standard.string(forKey: "SupportDirectory") { return URL(fileURLWithPath: override, isDirectory: true) }
        // 单元测试以 App 为宿主，不能读写真实记录。
        if ProcessInfo.processInfo.environment["XCTestConfigurationFilePath"] != nil {
            return FileManager.default.temporaryDirectory.appending(path: "IELTSExpertTests-\(ProcessInfo.processInfo.processIdentifier)", directoryHint: .isDirectory)
        }
        #endif
        return FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appending(path: "IELTSExpert", directoryHint: .isDirectory)
    }()

    static var packDirectory: URL { supportDirectory.appending(path: "Packs", directoryHint: .isDirectory) }

    private static func infoString(_ key: String) -> String? {
        guard let value = Bundle.main.object(forInfoDictionaryKey: key) as? String, !value.isEmpty else { return nil }
        return value
    }
}
