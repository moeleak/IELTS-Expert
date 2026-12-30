import Foundation
// This file is always there, unlike the generated one. So the build says what to do when the library is missing.
import IELTSCoreFFI

/// The messages come from the library, in the language of the interface.
extension PackError: LocalizedError {
    public var errorDescription: String? {
        switch self {
        case .NotAPack(let message), .UnsupportedVersion(let message), .Corrupted(let message), .ChecksumMismatch(let message), .EntryNotFound(let message),
            .InvalidPath(let message), .DuplicatePath(let message), .Io(let message), .RangeNotSupported(let message), .RemoteChanged(let message), .Http(let message),
            .Network(let message), .AppUpdateRequired(let message), .InvalidInstaller(let message), .InstallerUnavailable(let message), .Audio(let message), .AttemptNotFound(let message), .Cancelled(let message):
            message
        }
    }
}

extension RecordError: LocalizedError {
    public var errorDescription: String? {
        switch self {
        case .NewerVersion(let message), .Io(let message), .Database(let message): message
        }
    }
}
