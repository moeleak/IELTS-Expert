import Foundation

public enum PackError: Error, Equatable, Sendable {
    case notAPack
    case unsupportedVersion(major: Int, minor: Int)
    case corrupted(String)
    case checksumMismatch(path: String)
    case entryNotFound(String)
    case invalidPath(String)
    case duplicatePath(String)
    case io(String)
    /// The server ignored the Range request; carrying on would download the whole file.
    case rangeNotSupported
    case remoteChanged
    case http(status: Int)
    case network(String)
    case appUpdateRequired(version: String)
}

extension PackError: LocalizedError {
    public var errorDescription: String? {
        switch self {
        case .notAPack: Self.text("This is not a valid .ieltspack file.")
        case .unsupportedVersion(let major, let minor): Self.text("This question pack uses the newer format version %@. Update the app first.", "\(major).\(minor)")
        case .corrupted(let reason): Self.text("The question pack is damaged: %@", Self.text(reason))
        case .checksumMismatch(let path): Self.text("The question pack failed its integrity check: %@", path)
        case .entryNotFound(let path): Self.text("Missing from the question pack: %@", path)
        case .invalidPath(let path): Self.text("The question pack contains an invalid path: %@", path)
        case .duplicatePath(let path): Self.text("The question pack contains a duplicate path: %@", path)
        case .io(let reason): Self.text("Can’t read or write the file: %@", reason)
        case .rangeNotSupported: Self.text("The question pack server doesn’t support partial downloads.")
        case .remoteChanged: Self.text("The question pack on the server has changed. Check for updates again.")
        case .http(let status): Self.text("The question pack server returned an error (HTTP %@).", "\(status)")
        case .network(let reason): Self.text("The network connection failed: %@", Self.text(reason))
        case .appUpdateRequired(let version): Self.text("This question pack needs version %@ of the app or later.", version)
        }
    }

    /// Looks the message up in the `PackError` table of the host app. Without a translation, as in the command line tool, it stays in English.
    private static func text(_ message: String, _ argument: String? = nil) -> String {
        let format = Bundle.main.localizedString(forKey: message, value: message, table: "PackError")
        return argument.map { format.replacingOccurrences(of: "%@", with: $0) } ?? format
    }
}
