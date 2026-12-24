import Foundation
import Synchronization
@testable import IELTSCore
#if canImport(Glibc)
import Glibc
#else
import Darwin
#endif

/// A bucket on this computer with one question pack, and the latest release of the app. It answers requests for parts of a file, and can keep everybody waiting.
nonisolated final class TestServer: Sendable {
    private let listener: Int32
    private let files: [String: Data]
    private let waits = Mutex(false)
    let address: String

    /// While this is on, requests get no answer.
    var isWaiting: Bool {
        get { waits.withLock { $0 } }
        set { waits.withLock { $0 = newValue } }
    }

    init(pack: Data, manifest: PackManifest) throws {
        let release: [String: Any] = ["packID": manifest.packId, "version": manifest.contentVersion, "file": "pack.ieltspack", "size": pack.count, "minimumAppVersion": "1.0"]
        let name = "IELTS-Expert-9.0.0.dmg"
        let image: [String: Any] = ["name": name, "size": 5, "browser_download_url": "https://github.com/owner/app/releases/download/v9.0.0/\(name)"]
        let app: [String: Any] = ["tag_name": "v9.0.0", "body": "What is new", "draft": false, "prerelease": false, "assets": [image]]
        files = [
            "/latest.json": try JSONSerialization.data(withJSONObject: release), "/release.json": try JSONSerialization.data(withJSONObject: app), "/pack.ieltspack": pack,
        ]

        #if canImport(Glibc)
        let listener = socket(AF_INET, Int32(SOCK_STREAM.rawValue), 0)
        #else
        let listener = socket(AF_INET, SOCK_STREAM, 0)
        #endif
        self.listener = listener
        var place = sockaddr_in()
        place.sin_family = sa_family_t(AF_INET)
        place.sin_addr.s_addr = inet_addr("127.0.0.1")
        var size = socklen_t(MemoryLayout<sockaddr_in>.size)
        withUnsafeMutablePointer(to: &place) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                _ = bind(listener, $0, size)
                _ = listen(listener, 64)
                _ = getsockname(listener, $0, &size)
            }
        }
        address = "http://127.0.0.1:\(UInt16(bigEndian: place.sin_port))"
        let accepting = Thread { [weak self] in
            while true {
                let connection = accept(listener, nil, nil)
                guard connection >= 0, let self else { return }
                Thread { self.serve(connection) }.start()
            }
        }
        accepting.start()
    }

    func stop() {
        isWaiting = false
        shutdown(listener, Int32(SHUT_RDWR))
        close(listener)
    }

    private func serve(_ connection: Int32) {
        defer { close(connection) }
        var request = Data()
        var bytes = [UInt8](repeating: 0, count: 4096)
        while true {
            while request.range(of: Data("\r\n\r\n".utf8)) == nil {
                let count = recv(connection, &bytes, bytes.count, 0)
                guard count > 0 else { return }
                request += bytes[..<count]
            }
            let lines = String(decoding: request, as: UTF8.self).components(separatedBy: "\r\n")
            request = Data()
            while isWaiting { usleep(5000) }
            guard answer(lines, on: connection) else { return }
        }
    }

    private func answer(_ request: [String], on connection: Int32) -> Bool {
        let path = request[0].split(separator: " ").dropFirst().first.map(String.init)
        guard let file = path.flatMap({ files[$0] }) else { return send(Data("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n".utf8), to: connection) }
        var head = "HTTP/1.1 200 OK\r\n"
        var body = file
        if let range = request.first(where: { $0.lowercased().hasPrefix("range:") }) {
            let ends = range.drop { $0 != "=" }.dropFirst().split(separator: "-").compactMap { Int($0) }
            let last = min(ends.count > 1 ? ends[1] : file.count - 1, file.count - 1)
            body = file.subdata(in: ends[0]..<(last + 1))
            head = "HTTP/1.1 206 Partial Content\r\nContent-Range: bytes \(ends[0])-\(last)/\(file.count)\r\n"
        }
        return send(Data("\(head)ETag: \"1\"\r\nContent-Length: \(body.count)\r\n\r\n".utf8) + body, to: connection)
    }

    private func send(_ data: Data, to connection: Int32) -> Bool {
        data.withUnsafeBytes { bytes in
            var sent = 0
            while sent < bytes.count {
                #if canImport(Glibc)
                let count = Glibc.send(connection, bytes.baseAddress! + sent, bytes.count - sent, Int32(MSG_NOSIGNAL))
                #else
                let count = Darwin.send(connection, bytes.baseAddress! + sent, bytes.count - sent, 0)
                #endif
                guard count > 0 else { return false }
                sent += count
            }
            return true
        }
    }
}
