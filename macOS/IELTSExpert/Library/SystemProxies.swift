import CFNetwork
import Foundation
import IELTSCore
import Synchronization

/// Finds the proxy for an address in the network settings of the Mac: one that is entered there, or the one that a script chooses.
nonisolated final class SystemProxies: ProxyResolver {
    /// How long to wait for the server of a script.
    private let limit: TimeInterval
    /// Reads the settings each time, because the user may change them while the app is running.
    private let settings: @Sendable () -> [String: Any]
    /// What scripts said a moment ago. A download asks for every one of its many requests, and each time the script would be fetched again.
    private let answers = Mutex<[String: Answer]>([:])

    private struct Answer {
        var proxy: String?
        var expires: ContinuousClock.Instant
    }

    init(
        limit: TimeInterval = 5,
        settings: @escaping @Sendable () -> [String: Any] = { CFNetworkCopySystemProxySettings()?.takeRetainedValue() as? [String: Any] ?? [:] }
    ) {
        self.limit = limit
        self.settings = settings
    }

    func proxy(url: String) -> String? {
        guard let target = URL(string: url) else { return nil }
        let proxies = CFNetworkCopyProxiesForURL(target as CFURL, settings() as CFDictionary).takeRetainedValue()
        return address(of: proxies, for: target)
    }

    /// The first entry that can be used. The others are for the case that it fails, which isn't supported.
    private func address(of proxies: CFArray, for target: URL) -> String? {
        for proxy in proxies as? [[String: Any]] ?? [] {
            guard let type = proxy[kCFProxyTypeKey as String] as? String else { continue }
            if type == kCFProxyTypeNone as String {
                return nil
            } else if type == kCFProxyTypeHTTP as String || type == kCFProxyTypeHTTPS as String {
                // The second type is for addresses with HTTPS. The connection to the proxy itself isn't encrypted.
                if let address = address("http", of: proxy) { return address }
            } else if type == kCFProxyTypeSOCKS as String {
                if let address = address("socks5", of: proxy) { return address }
            } else if type == kCFProxyTypeAutoConfigurationURL as String {
                if let script = proxy[kCFProxyAutoConfigurationURLKey as String] as? URL { return answer(script, for: target) }
            } else if type == kCFProxyTypeAutoConfigurationJavaScript as String {
                guard let script = proxy[kCFProxyAutoConfigurationJavaScriptKey as String] as? String else { continue }
                var error: Unmanaged<CFError>?
                let found = CFNetworkCopyProxiesForAutoConfigurationScript(script as CFString, target as CFURL, &error)
                error?.release()
                return found.flatMap { address(of: $0.takeRetainedValue(), for: target) }
            }
        }
        return nil
    }

    private func address(_ scheme: String, of proxy: [String: Any]) -> String? {
        guard let host = proxy[kCFProxyHostNameKey as String] as? String, !host.isEmpty else { return nil }
        let port = (proxy[kCFProxyPortNumberKey as String] as? Int).map { ":\($0)" } ?? ""
        return "\(scheme)://\(host.contains(":") && !host.hasPrefix("[") ? "[\(host)]" : host)\(port)"
    }

    private func answer(_ script: URL, for target: URL) -> String? {
        let key = "\(script.absoluteString) \(target.absoluteString)"
        // One after the other: requests at the same time have the same question, and CFNetwork mixes up scripts that run in parallel.
        return answers.withLock { answers in
            if let known = answers[key], known.expires > .now { return known.proxy }
            // Like macOS itself, go without a proxy when the script can't be used.
            let proxy = run(script, for: target).flatMap { address(of: $0, for: target) }
            answers[key] = Answer(proxy: proxy, expires: .now + .seconds(60))
            return proxy
        }
    }

    /// Loads and runs a script. This keeps the thread waiting, which belongs to the library and is meant for that.
    private func run(_ script: URL, for target: URL) -> CFArray? {
        final class Result {
            var proxies: CFArray?
            var isFinished = false
        }
        let result = Result()
        var context = CFStreamClientContext(version: 0, info: Unmanaged.passUnretained(result).toOpaque(), retain: nil, release: nil, copyDescription: nil)
        let source = CFNetworkExecuteProxyAutoConfigurationURL(script as CFURL, target as CFURL, { info, proxies, error in
            let result = Unmanaged<Result>.fromOpaque(info).takeUnretainedValue()
            if error == nil { result.proxies = proxies }
            result.isFinished = true
            CFRunLoopStop(CFRunLoopGetCurrent())
        }, &context)

        let mode = CFRunLoopMode("IELTSExpert.ProxyScript" as CFString)
        CFRunLoopAddSource(CFRunLoopGetCurrent(), source, mode)
        // Without this, the source could still answer after the result is gone.
        defer { CFRunLoopSourceInvalidate(source) }
        let end = Date.now.addingTimeInterval(limit)
        while !result.isFinished, end.timeIntervalSinceNow > 0 { CFRunLoopRunInMode(mode, end.timeIntervalSinceNow, true) }
        return result.proxies
    }
}
