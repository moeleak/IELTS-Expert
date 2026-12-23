import Foundation
import IELTSPackKit
import Testing
@testable import IELTSExpert

/// Returns canned responses by address, without the network.
private struct StubFetcher: HTTPFetching {
    var responses: [String: Result<String, PackError>]

    func fetch(_ url: URL, range: Range<UInt64>, total: UInt64?, progress: @escaping @Sendable (Int) -> Void) async throws -> Data {
        throw PackError.rangeNotSupported
    }

    func fetch(_ url: URL, limit: Int) async throws -> Data {
        guard let response = responses[url.lastPathComponent] else { throw PackError.network("no canned response for \(url)") }
        return Data(try response.get().utf8)
    }
}

@MainActor
@Suite struct UpdateModelTests {
    private let bucket = URL(string: "https://bucket.example.com/ielts")!

    private func release(_ tag: String, draft: Bool = false, prerelease: Bool = false, repository: String = "owner/repo") -> String {
        let version = tag.trimmingPrefix("v")
        return """
        {"tag_name":"\(tag)","body":"Release notes","draft":\(draft),"prerelease":\(prerelease),"assets":[
          {"name":"IELTS-Expert-\(version).dmg","size":10,"browser_download_url":"https://github.com/\(repository)/releases/download/\(tag)/IELTS-Expert-\(version).dmg"},
          {"name":"IELTS-Expert-Offline-\(version).dmg","size":10,"browser_download_url":"https://github.com/\(repository)/releases/download/\(tag)/IELTS-Expert-Offline-\(version).dmg"}]}
        """
    }

    private func pack(_ version: String, minimum: String = "1.0.0") -> String {
        #"{"packID":"p","version":"\#(version)","file":"P-\#(version).ieltspack","size":10,"minimumAppVersion":"\#(minimum)"}"#
    }

    private func model(
        app: String = "1.9.0", offline: Bool = false, github: Result<String, PackError>, latest: Result<String, PackError>? = nil, defaults: UserDefaults? = nil
    ) -> UpdateModel {
        let fetcher = StubFetcher(responses: ["latest": github, "latest.json": latest ?? .success(pack("2026.12.22"))])
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent("UpdateModelTests-none")
        return UpdateModel(
            configuration: .init(appVersion: app, isOfflineEdition: offline, repository: "owner/repo", releaseEndpoint: AppRelease.endpoint(repository: "owner/repo"), packBaseURL: bucket),
            packLibrary: offline ? nil : PackLibrary(base: bucket, directory: directory, appVersion: app, fetcher: fetcher),
            fetcher: fetcher, defaults: defaults ?? Self.emptyDefaults())
    }

    private static func emptyDefaults() -> UserDefaults { UserDefaults(suiteName: "UpdateModelTests-\(UUID().uuidString)")! }

    @Test func comparesVersionsNumerically() async {
        let model = model(github: .success(release("v1.10.0")))
        #expect(await model.checkManually(installedPack: "2026.12.22") == .found)
        #expect(model.appUpdate?.version == "1.10.0")
        #expect(model.appUpdate?.notes == "Release notes")
        #expect(model.packUpdate == nil)
    }

    @Test(arguments: ["v1.9.0", "v1.8.5", "1.9"]) func sameOrOlderIsUpToDate(tag: String) async {
        #expect(await model(github: .success(release(tag))).checkManually(installedPack: "2026.12.22") == .upToDate)
    }

    @Test func draftsAndPrereleasesAreIgnored() async {
        #expect(await model(github: .success(release("v2.0", draft: true))).checkManually(installedPack: "2026.12.22") == .upToDate)
        #expect(await model(github: .success(release("v2.0", prerelease: true))).checkManually(installedPack: "2026.12.22") == .upToDate)
    }

    @Test func eachEditionGetsItsOwnInstaller() async {
        let standard = model(github: .success(release("v2.0.0")))
        _ = await standard.checkManually(installedPack: "2026.12.22")
        #expect(standard.appUpdate?.installer.absoluteString == "https://github.com/owner/repo/releases/download/v2.0.0/IELTS-Expert-2.0.0.dmg")

        let offline = model(offline: true, github: .success(release("v2.0.0")))
        _ = await offline.checkManually(installedPack: "2026.12.22")
        #expect(offline.appUpdate?.installer.absoluteString == "https://github.com/owner/repo/releases/tag/v2.0.0")
    }

    @Test func installerFromAnotherRepositoryIsRejected() async {
        let model = model(github: .success(release("v2.0.0", repository: "someone/else")))
        #expect(await model.checkManually(installedPack: "2026.12.22") == .failed(UpdateError.missingInstaller("2.0.0").localizedDescription))
        #expect(model.appUpdate == nil)
    }

    @Test func failuresAreExplained() async {
        #expect(await model(github: .failure(.http(status: 404))).checkManually(installedPack: "2026.12.22") == .upToDate)
        #expect(await model(github: .failure(.http(status: 403))).checkManually(installedPack: "2026.12.22") == .failed(UpdateError.rateLimited.localizedDescription))
        #expect(await model(github: .success("<html>")).checkManually(installedPack: "2026.12.22") == .failed(UpdateError.invalidResponse.localizedDescription))
        #expect(await model(github: .failure(.network("offline"))).checkManually(installedPack: "2026.12.22") == .failed(PackError.network("offline").localizedDescription))
    }

    @Test func packUpdateSurvivesGitHubFailure() async {
        let model = model(github: .failure(.network("offline")), latest: .success(pack("2027.1.3")))
        _ = await model.checkManually(installedPack: "2026.12.22")
        #expect(model.packUpdate?.release.version == "2027.1.3")
        #expect(model.packUpdate?.requiresAppUpdate == false)
    }

    @Test func packMayRequireNewerApp() async {
        let model = model(github: .success(release("v1.9.0")), latest: .success(pack("2027.1.3", minimum: "1.10")))
        #expect(await model.checkManually(installedPack: "2026.12.22") == .found)
        #expect(model.packUpdate?.requiresAppUpdate == true)
    }

    @Test func skippedVersionStaysHiddenUntilCheckedManually() async throws {
        let defaults = Self.emptyDefaults()
        let model = model(github: .success(release("v2.0.0")), defaults: defaults)
        _ = await model.checkManually(installedPack: "2026.12.22")
        model.skip(try #require(model.appUpdate))
        #expect(model.appUpdate == nil)

        let automatic = Task { await model.runAutomaticChecks { "2026.12.22" } }
        try await Task.sleep(for: .milliseconds(200))
        automatic.cancel()
        await automatic.value  // A manual check does nothing while another one is still running.
        #expect(model.appUpdate == nil)
        #expect(await model.checkManually(installedPack: "2026.12.22") == .found)
        #expect(model.appUpdate?.version == "2.0.0")
    }

    @Test(arguments: [false, true]) func packUpdateIsOnlyOfferedForThePackStillInUse(changesPack: Bool) async throws {
        let model = model(github: .success(release("v1.9.0")), latest: .success(pack("2027.1.3")))
        var installed: String? = "2026.12.22"
        let automatic = Task {
            await model.runAutomaticChecks {
                defer { if changesPack { installed = nil } }
                return installed
            }
        }
        try await Task.sleep(for: .milliseconds(200))
        automatic.cancel()
        await automatic.value
        #expect(model.packUpdate?.release.version == (changesPack ? nil : "2027.1.3"))
    }

    @Test func automaticCheckCanBeTurnedOff() async throws {
        let model = model(github: .success(release("v2.0.0")))
        model.checksAutomatically = false
        let automatic = Task { await model.runAutomaticChecks { "2026.12.22" } }
        try await Task.sleep(for: .milliseconds(200))
        automatic.cancel()
        await automatic.value
        #expect(model.appUpdate == nil)
    }
}
