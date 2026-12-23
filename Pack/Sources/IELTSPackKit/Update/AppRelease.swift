import Foundation

/// The fields used from the GitHub `releases/latest` endpoint.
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

    /// The first section of the notes, without its heading. The sections after it explain the download and installation.
    public var changes: String {
        let text = (notes ?? "").replacingOccurrences(of: "\r\n", with: "\n").trimmingCharacters(in: .whitespacesAndNewlines)
        guard text.hasPrefix("## ") else { return text }
        let section = text.drop { $0 != "\n" }
        return section[..<(section.range(of: "\n## ")?.lowerBound ?? section.endIndex)].trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// The DMG of the standard edition is attached to the release; only addresses in the configured repository are accepted.
    public func standardInstaller(repository: String) -> URL? {
        guard let version = SemanticVersion(tag) else { return nil }
        let name = "IELTS-Expert-\(version).dmg"
        return assets.first { asset in
            asset.name == name && asset.downloadURL.scheme == "https" && asset.downloadURL.host == "github.com"
                && asset.downloadURL.path.lowercased().hasPrefix("/\(repository.lowercased())/releases/download/")
        }?.downloadURL
    }

    /// The offline DMG exceeds GitHub's limit of 2 GiB per file and consists of several files, so this is the page that lists them.
    public func offlinePage(repository: String) -> URL? {
        guard let version = SemanticVersion(tag), assets.contains(where: { $0.name == "IELTS-Expert-Offline-\(version).dmg" }) else { return nil }
        return URL(string: "https://github.com/\(repository)/releases/tag/\(tag)")
    }
}
