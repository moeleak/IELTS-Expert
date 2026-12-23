import Foundation

/// Plays sound with the system. The app implements this together with `AudioOutput`.
nonisolated public protocol AudioOutputs: Sendable {
    /// Creates the output for one track. The library calls this on one of its threads while it opens an exercise, not on the main actor.
    ///
    /// Throw an `AudioError` when there can't be any sound.
    func makeOutput(for data: Data, format: AudioFormat, reports: AudioReports) throws -> any AudioOutput
}

/// What an output reports about its track, from any thread and at any time. It arrives a moment later, so it is safe to call this from inside a call of the output.
nonisolated public final class AudioReports: Sendable {
    public enum Report: Equatable, Sendable {
        /// The track has played to its end.
        case ended
        /// The track can't be played.
        case failed(String)
    }

    private let receive: @MainActor (Report) -> Void

    public init(_ receive: @escaping @MainActor (Report) -> Void) { self.receive = receive }

    public func ended() { send(.ended) }
    public func failed(_ reason: String) { send(.failed(reason)) }

    private func send(_ report: Report) {
        Task { @MainActor in receive(report) }
    }
}

/// Gives the reports to the library, and lets the exercises look for changes after each one.
nonisolated final class OutputFactory: AudioOutputFactory {
    private let outputs: any AudioOutputs
    private let group: SyncGroup

    init(_ outputs: any AudioOutputs, group: SyncGroup) {
        self.outputs = outputs
        self.group = group
    }

    func create(data: Data, format: AudioFormat, events: AudioEvents) throws -> AudioOutput {
        let reports = AudioReports { [group] report in
            group.change {
                switch report {
                case .ended: events.ended()
                case .failed(let reason): events.failed(reason: reason)
                }
            }
        }
        return try outputs.makeOutput(for: data, format: format, reports: reports)
    }
}
