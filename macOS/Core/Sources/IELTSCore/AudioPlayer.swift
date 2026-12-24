import Foundation
import Observation

/// The recording of an exercise. A practice has one track; a mock exam has an opening, its parts and an ending.
@Observable
public final class AudioPlayer: Synced {
    @ObservationIgnored public let core: CoreAudioPlayer

    public private(set) var trackIndex = 0
    /// The unit of the current track; nil for the opening and the ending of a mock exam.
    public private(set) var currentUnit: Int?
    public private(set) var currentTime: TimeInterval = 0
    /// Of the current track.
    public private(set) var duration: TimeInterval = 0
    public private(set) var isPlaying = false
    /// Why nothing can be heard, in the language of the interface.
    public private(set) var error: String?
    private var shownRate = 1.0

    @ObservationIgnored private let group: SyncGroup
    @ObservationIgnored private var revision: UInt64?
    @ObservationIgnored private var ticker: Task<Void, Never>?

    init(_ core: CoreAudioPlayer, group: SyncGroup) {
        self.core = core
        self.group = group
        sync()
    }

    /// 1 is the normal speed. See `audioRates()` for the ones to choose from.
    public var rate: Double {
        get { shownRate }
        set { group.change { core.setRate(rate: newValue) } }
    }

    public func play() { group.change { core.play() } }
    public func pause() { group.change { core.pause() } }
    public func toggle() { group.change { core.toggle() } }
    public func seek(to time: TimeInterval) { group.change { core.seek(position: time) } }
    public func skip(by seconds: TimeInterval) { group.change { core.skip(seconds: seconds) } }

    func sync() {
        let revision = core.revision()
        guard revision != self.revision else { return }
        self.revision = revision
        let state = core.state()
        update(\.trackIndex, to: state.trackIndex)
        update(\.currentUnit, to: state.currentUnit)
        update(\.currentTime, to: state.currentTime)
        update(\.duration, to: state.duration)
        update(\.isPlaying, to: state.isPlaying)
        update(\.error, to: state.error)
        update(\.shownRate, to: state.rate)
        if isPlaying { startTicker() } else { stopTicker() }
    }

    /// The library follows the position of the sound only when it is asked to.
    private func startTicker() {
        guard ticker == nil else { return }
        ticker = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .milliseconds(30))
                guard !Task.isCancelled, let self else { return }
                group.change { core.tick() }
            }
        }
    }

    private func stopTicker() {
        ticker?.cancel()
        ticker = nil
    }
}
