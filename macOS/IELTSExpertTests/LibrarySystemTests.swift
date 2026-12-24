import Foundation
import IELTSCore
import Network
import Synchronization
import Testing
@testable import IELTSExpert

/// What the library uses of macOS.
@MainActor @Suite struct LibrarySystemTests {
    // MARK: Sound

    /// Silence with a length in seconds.
    private func recording(_ seconds: Double) -> Data {
        let bytes = Int(8000 * seconds) * 2
        func number(_ value: Int, _ size: Int) -> Data { Data((0..<size).map { UInt8(truncatingIfNeeded: value >> (8 * $0)) }) }
        let format = number(16, 4) + number(1, 2) + number(1, 2) + number(8000, 4) + number(16000, 4) + number(2, 2) + number(16, 2)
        return Data("RIFF".utf8) + number(36 + bytes, 4) + Data("WAVEfmt ".utf8) + format + Data("data".utf8) + number(bytes, 4) + Data(count: bytes)
    }

    private final class Received {
        var reports: [AudioReports.Report] = []
        func wait(for count: Int) async throws {
            for _ in 0..<500 where reports.count < count { try await Task.sleep(for: .milliseconds(10)) }
        }
    }

    /// Creates it like the library does, away from the main thread.
    private func makeOutput(_ data: Data, _ received: Received) async throws -> any AudioOutput {
        let reports = AudioReports { received.reports.append($0) }
        return try await Task.detached {
            try SystemAudio().makeOutput(for: data, format: AudioFormat(contentType: "audio/wav", start: 44, length: data.count - 44, duration: 0), reports: reports)
        }.value
    }

    @Test func aTrackEndsAtItsDuration() async throws {
        let received = Received()
        let output = try await makeOutput(recording(0.4), received)
        #expect(abs(output.duration() - 0.4) < 0.01)
        #expect(output.position() == 0)
        output.setRate(rate: 1.5)
        output.play()
        #expect(received.reports.isEmpty)
        try await received.wait(for: 1)
        #expect(received.reports == [.ended])
        #expect(output.position() == output.duration())
        output.pause()
        #expect(output.position() == output.duration())

        output.setPosition(seconds: 0.1)
        #expect(abs(output.position() - 0.1) < 0.01)
        output.play()
        try await received.wait(for: 2)
        #expect(received.reports == [.ended, .ended])
        output.close()
    }

    /// Nothing else runs on the main actor meanwhile.
    private func keepBusy(for seconds: TimeInterval) { Thread.sleep(forTimeInterval: seconds) }

    @Test func movingBackAtTheEndGoesOn() async throws {
        let received = Received()
        let output = try await makeOutput(recording(0.3), received)
        output.play()
        // The end is reported after the library has moved.
        keepBusy(for: 0.6)
        #expect(output.position() == output.duration())
        output.setPosition(seconds: 0.05)
        #expect(output.position() == 0.05)
        let start = ContinuousClock.now
        try await received.wait(for: 1)
        #expect(received.reports == [.ended] && ContinuousClock.now - start > .milliseconds(200))
        output.close()
    }

    /// For example because there is no sound output any more. Nobody is told about it.
    @Test func aSoundThatMacOSStopsKeepsItsPosition() async throws {
        let received = Received()
        let output = try #require(try await makeOutput(recording(5), received) as? SystemAudioOutput)
        output.setPosition(seconds: 2)
        output.play()
        output.player?.pause()
        #expect(abs(output.position() - 2) < 0.5)
        output.pause()
        #expect(abs(output.position() - 2) < 0.5)
        // The user tries it again.
        output.play()
        #expect(abs(output.position() - 2) < 0.5)
        #expect(received.reports.isEmpty)
        output.close()
    }

    @Test func otherDataIsNoRecording() async throws {
        await #expect(throws: AudioError.self) { _ = try await makeOutput(Data("Not a sound".utf8), Received()) }
    }

    // MARK: Settings

    @Test func theLibraryKnowsTheApp() {
        AppConfiguration.setLibraryLanguage()
        #expect(language() == (Bundle.main.preferredLocalizations.first == "zh-Hans" ? .chinese : .english))
        let configuration = AppConfiguration.library
        #expect(configuration.version == AppConfiguration.version && !configuration.isOfflineEdition())
        #expect(configuration.records() == AppConfiguration.supportDirectory.appending(path: "Records.sqlite").path)
    }

    @Test func settingsOfEarlierVersionsAreKept() throws {
        let suite = "LibrarySystemTests-\(UUID().uuidString)"
        let defaults = try #require(UserDefaults(suiteName: suite))
        defer { defaults.removePersistentDomain(forName: suite) }
        let folder = URL.temporaryDirectory.appending(path: suite, directoryHint: .isDirectory)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let file = folder.appending(path: "Mine.ieltspack")
        try Data().write(to: file)

        let preferences = SavedPreferences(defaults)
        #expect(preferences.customPack() == nil && !preferences.usesOnlinePack() && preferences.checksForUpdates() && preferences.skippedVersion() == nil)

        // The way version 1.0 saved them.
        defaults.set(try file.bookmarkData(), forKey: "CustomPack")
        defaults.set(true, forKey: "UsesOnlinePack")
        defaults.set(false, forKey: "AutomaticUpdateChecks")
        defaults.set("1.2.0", forKey: "SkippedAppVersion")
        #expect(preferences.customPack().map { URL(filePath: $0).lastPathComponent } == "Mine.ieltspack")
        #expect(preferences.usesOnlinePack() && !preferences.checksForUpdates() && preferences.skippedVersion() == "1.2.0")

        // It finds the file again after it was renamed.
        let renamed = folder.appending(path: "Renamed.ieltspack")
        preferences.setCustomPack(path: file.path)
        try FileManager.default.moveItem(at: file, to: renamed)
        #expect(preferences.customPack().map { URL(filePath: $0).lastPathComponent } == "Renamed.ieltspack")

        preferences.setCustomPack(path: nil)
        preferences.setUsesOnlinePack(value: false)
        preferences.setSkippedVersion(version: nil)
        #expect(preferences.customPack() == nil && !preferences.usesOnlinePack() && preferences.skippedVersion() == nil)
    }

    @Test func theDiskOfAFutureFolderHasRoom() {
        let folder = URL.temporaryDirectory.appending(path: "missing/folder")
        #expect((SystemDiskSpace().available(folder: folder.path) ?? 0) > 1 << 20)
    }

    // MARK: Proxies

    private func proxies(_ settings: [CFString: Any], limit: TimeInterval = 5) -> SystemProxies {
        // Only numbers, texts and lists.
        nonisolated(unsafe) let settings = settings as [String: Any]
        return SystemProxies(limit: limit) { settings }
    }

    @Test func enteredProxiesAreUsed() {
        let web = proxies([
            kCFNetworkProxiesHTTPEnable: 1, kCFNetworkProxiesHTTPProxy: "10.0.0.1", kCFNetworkProxiesHTTPPort: 8080,
            kCFNetworkProxiesHTTPSEnable: 1, kCFNetworkProxiesHTTPSProxy: "proxy.example.com", kCFNetworkProxiesHTTPSPort: 7890,
            kCFNetworkProxiesExceptionsList: ["*.local", "direct.example.com"],
        ])
        #expect(web.proxy(url: "http://bucket.example.com") == "http://10.0.0.1:8080")
        #expect(web.proxy(url: "https://bucket.example.com") == "http://proxy.example.com:7890")
        #expect(web.proxy(url: "https://direct.example.com") == nil)

        let socks = proxies([kCFNetworkProxiesSOCKSEnable: 1, kCFNetworkProxiesSOCKSProxy: "127.0.0.1", kCFNetworkProxiesSOCKSPort: 7891])
        #expect(socks.proxy(url: "https://bucket.example.com") == "socks5://127.0.0.1:7891")
        #expect(proxies([:]).proxy(url: "https://bucket.example.com") == nil)
        // Whatever this Mac uses, asking for it works.
        _ = SystemProxies().proxy(url: "https://bucket.example.com")
    }

    private static let script = "function FindProxyForURL(url, host) { return host == 'direct.example.com' ? 'DIRECT' : 'PROXY 10.0.0.2:3128'; }"

    @Test func aScriptChoosesTheProxy() async throws {
        let server = try await ScriptServer(answer: Self.script)
        let resolver = proxies([kCFNetworkProxiesProxyAutoConfigEnable: 1, kCFNetworkProxiesProxyAutoConfigURLString: "http://127.0.0.1:\(server.port)/proxy.pac"])
        // Like the library, on threads of its own and several at once.
        let tasks = (0..<8).map { _ in Task.detached { resolver.proxy(url: "https://bucket.example.com") } }
        var found: [String?] = []
        for task in tasks { found.append(await task.value) }
        #expect(found == Array(repeating: "http://10.0.0.2:3128", count: 8))
        // Nobody waits for the script a second time.
        let requests = server.requests
        #expect(resolver.proxy(url: "https://bucket.example.com") == "http://10.0.0.2:3128")
        #expect(server.requests == requests)
        #expect(await Task.detached { resolver.proxy(url: "https://direct.example.com") }.value == nil)
    }

    @Test func aScriptThatDoesNotAnswerIsGivenUp() async throws {
        let server = try await ScriptServer(answer: nil)
        let resolver = proxies([kCFNetworkProxiesProxyAutoConfigEnable: 1, kCFNetworkProxiesProxyAutoConfigURLString: "http://127.0.0.1:\(server.port)/proxy.pac"], limit: 2)
        // Measured where it runs, because the other tests keep the main actor busy.
        let ask: @Sendable () -> (proxy: String?, time: Duration) = {
            let start = ContinuousClock.now
            return (resolver.proxy(url: "https://bucket.example.com"), ContinuousClock.now - start)
        }
        let first = await Task.detached { ask() }.value, second = await Task.detached { ask() }.value
        #expect(first.proxy == nil && first.time >= .seconds(1.9) && first.time < .seconds(10))
        // The next request doesn't wait again.
        #expect(second.proxy == nil && second.time < .seconds(1))
    }
}

/// Sends the same script to everybody who connects, or nothing at all.
private nonisolated final class ScriptServer: Sendable {
    private let listener: NWListener
    private let count = Mutex(0)

    var port: UInt16 { listener.port?.rawValue ?? 0 }
    var requests: Int { count.withLock { $0 } }

    init(answer: String?) async throws {
        let listener = try NWListener(using: .tcp, on: .any)
        self.listener = listener
        let queue = DispatchQueue(label: "ScriptServer")
        listener.newConnectionHandler = { [weak self] connection in
            connection.start(queue: queue)
            guard let answer else { return }
            self?.count.withLock { $0 += 1 }
            connection.receive(minimumIncompleteLength: 1, maximumLength: 65536) { _, _, _, _ in
                let head = "HTTP/1.1 200 OK\r\nContent-Type: application/x-ns-proxy-autoconfig\r\nContent-Length: \(answer.utf8.count)\r\nConnection: close\r\n\r\n"
                connection.send(content: Data((head + answer).utf8), completion: .contentProcessed { _ in connection.cancel() })
            }
        }
        await withCheckedContinuation { (ready: CheckedContinuation<Void, Never>) in
            listener.stateUpdateHandler = { state in
                if case .ready = state { ready.resume() }
            }
            listener.start(queue: queue)
        }
    }

    deinit { listener.cancel() }
}
