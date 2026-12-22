import Foundation

/// 存储桶里的 `latest.json`，说明最新题库包是哪一个。
public struct PackRelease: Codable, Hashable, Sendable {
    public static let fileName = "latest.json"

    public var packID: String
    public var version: String
    public var file: String
    public var size: UInt64
    public var minimumAppVersion: String

    public init(packID: String, version: String, file: String, size: UInt64, minimumAppVersion: String) {
        self.packID = packID
        self.version = version
        self.file = file
        self.size = size
        self.minimumAppVersion = minimumAppVersion
    }

    /// 清单只能给出文件名，下载地址始终位于内置的存储桶下。
    public func url(in base: URL) throws -> URL {
        guard file.hasSuffix(".ieltspack"), !file.hasPrefix("."),
              file.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || "-_.".contains($0)) })
        else { throw PackError.invalidPath(file) }
        return base.appendingPathComponent(file)
    }

    public func isNewer(than installed: String) -> Bool {
        guard let new = SemanticVersion(version), let old = SemanticVersion(installed) else { return false }
        return new > old
    }

    public func supports(appVersion: String) -> Bool {
        guard let required = SemanticVersion(minimumAppVersion), let current = SemanticVersion(appVersion) else { return false }
        return current >= required
    }
}
