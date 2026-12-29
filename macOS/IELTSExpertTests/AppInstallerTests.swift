import Foundation
import Testing
@testable import IELTSExpert

@MainActor @Suite struct AppInstallerTests {
    @Test func onlyTheCorrectEditionOfTheOfferedReleaseIsAccepted() {
        let repository = "example/expert"
        let prefix = "https://github.com/\(repository)/releases/download/v1.2.3/"
        func accepts(_ url: String, offline: Bool = false) -> Bool {
            AppInstaller.accepts(URL(string: url), version: "1.2.3", repository: repository, offline: offline)
        }
        let standard = prefix + "IELTS-Expert-1.2.3.dmg"
        let offline = prefix + "IELTS-Expert-Offline-Update-1.2.3.zip"
        #expect(accepts(standard))
        #expect(accepts(offline, offline: true))
        #expect(!accepts(standard, offline: true))
        #expect(!accepts(offline))
        #expect(!accepts(standard.replacingOccurrences(of: "github.com", with: "elsewhere.example")))
        #expect(!accepts(standard.replacingOccurrences(of: "/v1.2.3/", with: "/v1.2.2/")))
        #expect(!accepts(standard + "?redirect=other"))
    }

    @Test func theStandardEditionDoesNotAdoptAnotherInstallationsPack() throws {
        let folder = FileManager.default.temporaryDirectory.appending(path: UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: folder) }
        let original = folder.appending(path: "original.ieltspack")
        let installed = OfflinePack(embedded: original, isUpdate: false, supportDirectory: folder)
        let updated = OfflinePack(embedded: nil, isUpdate: true, supportDirectory: folder)
        let standard = OfflinePack(embedded: nil, isUpdate: false, supportDirectory: folder)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let records = folder.appending(path: "Records.sqlite")
        try Data("records".utf8).write(to: records)
        for contents in ["first", "second"] {
            let data = Data(contents.utf8)
            try data.write(to: original)
            try installed.prepareForUpdate()
            try FileManager.default.removeItem(at: original)
            let source = try #require(updated.source)
            #expect(try Data(contentsOf: source) == data)
            try updated.prepareForUpdate()
            try standard.prepareForUpdate()
            #expect(standard.source == nil)
            #expect(try Data(contentsOf: records) == Data("records".utf8))
        }
    }

    @Test func missingOrEmptySourcesDoNotEraseTheStoredPack() throws {
        let folder = FileManager.default.temporaryDirectory.appending(path: UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: folder) }
        let original = folder.appending(path: "original.ieltspack")
        let offline = OfflinePack(embedded: original, isUpdate: false, supportDirectory: folder)
        let updated = OfflinePack(embedded: nil, isUpdate: true, supportDirectory: folder)
        #expect(throws: (any Error).self) { try updated.prepareForUpdate() }
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let data = Data("intact".utf8)
        try data.write(to: original)
        try offline.prepareForUpdate()
        try Data().write(to: original)
        #expect(throws: (any Error).self) { try offline.prepareForUpdate() }
        #expect(try Data(contentsOf: offline.preserved) == data)
    }
}
