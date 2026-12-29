import Foundation

/// Full offline installers contain a pack. Their smaller, offline-only updates reuse it outside the app bundle.
/// A standard installation ignores that copy, even if the same user previously installed the offline edition.
nonisolated struct OfflinePack: Sendable {
    let embedded: URL?
    let isUpdate: Bool
    let supportDirectory: URL

    var preserved: URL { supportDirectory.appending(path: "Offline/IELTS-Expert.ieltspack") }
    var source: URL? { embedded ?? (isUpdate ? preserved : nil) }

    /// Finish the copy before Sparkle can schedule an installation. A failed copy leaves the old file intact.
    func prepareForUpdate() throws {
        guard var source else { return }
        source.removeAllCachedResourceValues()
        let values = try source.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey])
        guard values.isRegularFile == true, let size = values.fileSize, size > 0 else { throw CocoaError(.fileReadCorruptFile) }
        guard embedded != nil else { return }

        let manager = FileManager.default
        let folder = preserved.deletingLastPathComponent()
        try manager.createDirectory(at: folder, withIntermediateDirectories: true)
        let staging = folder.appending(path: UUID().uuidString)
        defer { try? manager.removeItem(at: staging) }
        try manager.copyItem(at: source, to: staging)
        guard try staging.resourceValues(forKeys: [.fileSizeKey]).fileSize == size else { throw CocoaError(.fileReadCorruptFile) }
        if manager.fileExists(atPath: preserved.path) {
            _ = try manager.replaceItemAt(preserved, withItemAt: staging, options: .usingNewMetadataOnly)
        } else {
            try manager.moveItem(at: staging, to: preserved)
        }
    }
}
