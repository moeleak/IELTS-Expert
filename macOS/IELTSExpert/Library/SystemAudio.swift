import AVFoundation
import IELTSCore
import UniformTypeIdentifiers

/// Plays the recordings of the library with macOS.
nonisolated struct SystemAudio: AudioOutputs {
    func makeOutput(for data: Data, format: AudioFormat, reports: AudioReports) throws -> any AudioOutput {
        do {
            return try SystemAudioOutput(data, type: UTType(mimeType: format.contentType), reports: reports)
        } catch {
            throw AudioError.Failed(reason: error.localizedDescription)
        }
    }
}

/// The library calls this from any of its threads and from the main actor, and the player reports to its delegate on the main thread.
nonisolated final class SystemAudioOutput: NSObject, AudioOutput, AVAudioPlayerDelegate, @unchecked Sendable {
    private let data: Data
    private let type: UTType?
    private let reports: AudioReports
    private let length: TimeInterval

    private let lock = NSLock()
    /// Nil after a failure, until the next attempt.
    private(set) var player: AVAudioPlayer?
    /// Where the next attempt goes on.
    private var failedPosition: TimeInterval = 0
    private var speed: Float = 1
    private var shouldPlay = false
    private var hasEnded = false
    /// Where to go on when the library has moved a sound that ended a moment ago. The player only starts again after it has told its delegate.
    private var nextPosition: TimeInterval?

    init(_ data: Data, type: UTType?, reports: AudioReports) throws {
        self.data = data
        self.type = type
        self.reports = reports
        let player = try AVAudioPlayer(data: data, fileTypeHint: type?.identifier)
        self.player = player
        length = player.duration
        super.init()
        prepare(player)
    }

    private func prepare(_ player: AVAudioPlayer) {
        player.enableRate = true
        player.rate = speed
        player.delegate = self
        player.prepareToPlay()
    }

    // MARK: Calls of the library

    func duration() -> Double { length }

    func position() -> Double {
        lock.withLock {
            guard let player else { return failedPosition }
            if let nextPosition { return nextPosition }
            // Read before asking whether it has ended, because it may end in between.
            let time = player.currentTime
            return hasEnded || isEnding(player) ? length : time
        }
    }

    func setPosition(seconds: Double) {
        lock.withLock {
            hasEnded = false
            failedPosition = seconds
            guard let player else { return }
            if shouldPlay, !player.isPlaying { nextPosition = seconds } else { player.currentTime = seconds }
        }
    }

    func setRate(rate: Double) {
        lock.withLock {
            speed = Float(rate)
            player?.rate = speed
        }
    }

    func play() {
        lock.withLock {
            hasEnded = false
            do {
                let player = try player ?? AVAudioPlayer(data: data, fileTypeHint: type?.identifier)
                if self.player == nil {
                    self.player = player
                    prepare(player)
                    player.currentTime = failedPosition
                }
                start(player)
            } catch {
                reports.failed(error.localizedDescription)
            }
        }
    }

    func pause() {
        lock.withLock {
            guard let player else { return }
            if let nextPosition {
                player.currentTime = nextPosition
            } else if isEnding(player) {
                hasEnded = true
            }
            nextPosition = nil
            shouldPlay = false
            player.pause()
        }
    }

    func close() {
        lock.withLock {
            shouldPlay = false
            player?.delegate = nil
            player?.stop()
            player = nil
        }
    }

    // MARK: Reports of the player

    func audioPlayerDidFinishPlaying(_ player: AVAudioPlayer, successfully isComplete: Bool) {
        lock.withLock {
            guard player === self.player, shouldPlay, !player.isPlaying else { return }
            guard isComplete else { return fail(player, String(localized: "The recording is damaged.")) }
            if let nextPosition {
                player.currentTime = nextPosition
                self.nextPosition = nil
                start(player)
                return
            }
            shouldPlay = false
            hasEnded = true
            reports.ended()
        }
    }

    func audioPlayerDecodeErrorDidOccur(_ player: AVAudioPlayer, error: (any Error)?) {
        lock.withLock {
            guard player === self.player else { return }
            fail(player, error?.localizedDescription ?? String(localized: "The recording is damaged."))
        }
    }

    /// The player is back at 0 as soon as it has ended, but tells its delegate later. At any other position macOS has stopped it without telling anybody.
    private func isEnding(_ player: AVAudioPlayer) -> Bool { shouldPlay && !player.isPlaying && player.currentTime == 0 }

    private func start(_ player: AVAudioPlayer) {
        shouldPlay = player.play()
        if !shouldPlay { fail(player, String(localized: "macOS couldn’t start the playback.")) }
    }

    private func fail(_ player: AVAudioPlayer, _ reason: String) {
        failedPosition = nextPosition ?? player.currentTime
        nextPosition = nil
        shouldPlay = false
        player.delegate = nil
        self.player = nil
        reports.failed(reason)
    }
}
