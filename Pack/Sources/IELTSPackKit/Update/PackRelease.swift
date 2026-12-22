import Foundation

/// The `latest.json` in the bucket, which names the newest pack.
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

    /// The file can only give a name; downloads always come from the built-in bucket.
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
