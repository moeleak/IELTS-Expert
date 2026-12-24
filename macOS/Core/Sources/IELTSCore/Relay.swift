import Synchronization

/// Learns on any thread that a model of the library has changed, and lets the class around it look at the new state on the main actor.
nonisolated final class ChangeRelay: LibraryObserver, UpdateObserver {
    /// Notices that arrive before the main actor has looked count as one.
    private let isWaiting = Mutex(false)
    @MainActor weak var target: (any Synced)?

    @MainActor init() {}

    func changed() {
        let isFirst = isWaiting.withLock { isWaiting in
            defer { isWaiting = true }
            return !isWaiting
        }
        guard isFirst else { return }
        Task { @MainActor in
            isWaiting.withLock { $0 = false }
            target?.sync()
        }
    }
}

nonisolated final class ProgressRelay: ProgressObserver {
    private let report: @MainActor (DownloadProgress) -> Void

    init(_ report: @escaping @MainActor (DownloadProgress) -> Void) { self.report = report }

    func progress(received: UInt64, total: UInt64) {
        Task { @MainActor in report(DownloadProgress(received: received, total: total)) }
    }
}

/// Stops the call in the library when the task of its caller is cancelled. The caller gets a `CancellationError` then, like from a function in Swift.
///
/// `PackError.Cancelled` stays what it is when something else was the reason, such as another question pack.
func cancellable<Result: Sendable>(_ call: (Cancellation) async throws -> Result) async throws -> Result {
    let cancellation = Cancellation()
    do {
        return try await withTaskCancellationHandler { try await call(cancellation) } onCancel: { cancellation.cancel() }
    } catch PackError.Cancelled where Task.isCancelled {
        throw CancellationError()
    }
}
