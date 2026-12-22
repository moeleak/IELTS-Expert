import Foundation

/// GitHub `releases/latest` 接口中用到的字段。
public struct AppRelease: Decodable, Hashable, Sendable {
    public struct Asset: Decodable, Hashable, Sendable {
        public var name: String
        public var downloadURL: URL
        public var size: Int

        private enum CodingKeys: String, CodingKey { case name, size, downloadURL = "browser_download_url" }
    }

    public var tag: String
    public var notes: String?
    public var isDraft: Bool
    public var isPrerelease: Bool
    public var assets: [Asset]

    private enum CodingKeys: String, CodingKey {
        case tag = "tag_name", notes = "body", isDraft = "draft", isPrerelease = "prerelease", assets
    }

    public static func endpoint(repository: String) -> URL? {
        URL(string: "https://api.github.com/repos/\(repository)/releases/latest")
    }

    public func isNewer(than current: String) -> Bool {
        guard !isDraft, !isPrerelease, let new = SemanticVersion(tag), let old = SemanticVersion(current) else { return false }
        return new > old
    }

    /// 在线版 DMG 是 Release 附件，只接受来自指定仓库的地址。
    public func onlineInstaller(repository: String) -> URL? {
        guard let version = SemanticVersion(tag) else { return nil }
        let name = "IELTS-Expert-Online-\(version).dmg"
        return assets.first { asset in
            asset.name == name && asset.downloadURL.scheme == "https" && asset.downloadURL.host == "github.com"
                && asset.downloadURL.path.lowercased().hasPrefix("/\(repository.lowercased())/releases/download/")
        }?.downloadURL
    }

    /// 离线版超过 GitHub 单文件 2 GiB 上限，放在存储桶中。
    public func offlineInstaller(in base: URL) -> URL? {
        SemanticVersion(tag).map { base.appendingPathComponent("IELTS-Expert-Offline-\($0).dmg") }
    }
}
