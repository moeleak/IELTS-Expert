import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

public protocol HTTPFetching: Sendable {
    /// Only accepts `206 Partial Content`. When `total` is known, the length reported by the server has to match it.
    func fetch(_ url: URL, range: Range<UInt64>, total: UInt64?, progress: @escaping @Sendable (Int) -> Void) async throws -> Data
    /// Reads a small file and stops once it exceeds `limit` bytes.
    func fetch(_ url: URL, limit: Int) async throws -> Data
}

/// Judges the status as soon as the headers arrive, so that a server returning the whole file is stopped at once.
public final class HTTPFetcher: NSObject, HTTPFetching, @unchecked Sendable {
    private struct Job {
        var range: Range<UInt64>?
        var total: UInt64?
        var limit: Int
        var progress: @Sendable (Int) -> Void
        var continuation: CheckedContinuation<Data, any Error>
        var buffer = Data()
        var failure: PackError?
    }

    private let lock = NSLock()
    private var jobs: [Int: Job] = [:]
    private var finishedEarly: [Int: PackError] = [:]
    private var session: URLSession!

    public init(timeout: TimeInterval = 30) {
        super.init()
        let configuration = URLSessionConfiguration.ephemeral
        configuration.requestCachePolicy = .reloadIgnoringLocalCacheData
        configuration.urlCache = nil
        configuration.timeoutIntervalForRequest = timeout
        session = URLSession(configuration: configuration, delegate: self, delegateQueue: nil)
    }

    public func fetch(_ url: URL, range: Range<UInt64>, total: UInt64?, progress: @escaping @Sendable (Int) -> Void) async throws -> Data {
        guard !range.isEmpty else { return Data() }
        var request = URLRequest(url: url)
        request.setValue("bytes=\(range.lowerBound)-\(range.upperBound - 1)", forHTTPHeaderField: "Range")
        // Compressed transfers would make byte ranges meaningless.
        request.setValue("identity", forHTTPHeaderField: "Accept-Encoding")
        let data = try await perform(request, range: range, total: total, limit: Int(range.upperBound - range.lowerBound), progress: progress)
        guard data.count == Int(range.upperBound - range.lowerBound) else { throw PackError.network("the connection was interrupted") }
        return data
    }

    public func fetch(_ url: URL, limit: Int) async throws -> Data {
        try await perform(URLRequest(url: url), range: nil, total: nil, limit: limit, progress: { _ in })
    }

    private func perform(_ request: URLRequest, range: Range<UInt64>?, total: UInt64?, limit: Int, progress: @escaping @Sendable (Int) -> Void) async throws -> Data {
        try Task.checkCancellation()
        let task = session.dataTask(with: request)
        return try await withTaskCancellationHandler {
            do {
                return try await withCheckedThrowingContinuation { continuation in
                    let early = lock.withLock { () -> PackError? in
                        if let error = finishedEarly.removeValue(forKey: task.taskIdentifier) { return error }
                        jobs[task.taskIdentifier] = Job(range: range, total: total, limit: limit, progress: progress, continuation: continuation)
                        return nil
                    }
                    if let early { continuation.resume(throwing: early) } else { task.resume() }
                }
            } catch {
                try Task.checkCancellation()
                throw error
            }
        } onCancel: {
            task.cancel()
        }
    }

    private func check(_ response: URLResponse, for job: Job) -> PackError? {
        guard let http = response as? HTTPURLResponse else { return .network("the response is invalid") }
        guard let range = job.range else {
            return http.statusCode == 200 ? nil : .http(status: http.statusCode)
        }
        switch http.statusCode {
        case 206: break
        case 200: return .rangeNotSupported
        case 416: return .remoteChanged
        default: return .http(status: http.statusCode)
        }
        // Such as "bytes 0-63/3400000000".
        guard let header = http.value(forHTTPHeaderField: "Content-Range"),
              let match = header.wholeMatch(of: /bytes (\d+)-(\d+)\/(\d+|\*)/),
              UInt64(match.output.1) == range.lowerBound, UInt64(match.output.2) == range.upperBound - 1
        else { return .rangeNotSupported }
        if let expected = job.total, let actual = UInt64(match.output.3), actual != expected { return .remoteChanged }
        return nil
    }
}

extension HTTPFetcher: URLSessionDataDelegate {
    public func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive response: URLResponse, completionHandler: @escaping (URLSession.ResponseDisposition) -> Void) {
        let allowed = lock.withLock { () -> Bool in
            guard let job = jobs[dataTask.taskIdentifier] else { return false }
            guard let failure = check(response, for: job) else { return true }
            jobs[dataTask.taskIdentifier]?.failure = failure
            return false
        }
        completionHandler(allowed ? .allow : .cancel)
    }

    public func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive data: Data) {
        let id = dataTask.taskIdentifier
        let (report, exceeded) = lock.withLock { () -> ((@Sendable (Int) -> Void, Int)?, Bool) in
            // A little data may still arrive after the response is rejected; it must not hide the original error.
            guard var job = jobs[id], job.failure == nil else { return (nil, true) }
            jobs[id] = nil // Take it out before appending to avoid copying the buffer
            job.buffer.append(data)
            let exceeded = job.buffer.count > job.limit
            if exceeded { job.failure = .corrupted("the server returned too much data") }
            let report = (job.progress, job.buffer.count)
            jobs[id] = job
            return (report, exceeded)
        }
        if exceeded { dataTask.cancel() } else if let report { report.0(report.1) }
    }

    /// Redirects must not downgrade from HTTPS.
    public func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        let downgraded = task.originalRequest?.url?.scheme == "https" && request.url?.scheme != "https"
        completionHandler(downgraded ? nil : request)
    }

    public func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: (any Error)?) {
        let failure = error.map { PackError.network($0.localizedDescription) }
        let job = lock.withLock { () -> Job? in
            let job = jobs.removeValue(forKey: task.taskIdentifier)
            if job == nil { finishedEarly[task.taskIdentifier] = failure ?? .network("the request was cancelled") }
            return job
        }
        guard let job else { return }
        if let failure = job.failure ?? failure {
            job.continuation.resume(throwing: failure)
        } else {
            job.continuation.resume(returning: job.buffer)
        }
    }
}
