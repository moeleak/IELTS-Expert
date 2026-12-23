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
    private var player: AVAudioPlayer?
    /// Where the next attempt goes on.
    private var failedPosition: TimeInterval = 0
    private var speed: Float = 1
    private var shouldPlay = false
    private var hasEnded = false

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
            // The player is back at 0 as soon as it has ended, but tells its delegate later.
            return hasEnded || shouldPlay && !player.isPlaying ? length : player.currentTime
        }
    }

    func setPosition(seconds: Double) {
        lock.withLock {
            hasEnded = false
            failedPosition = seconds
            player?.currentTime = seconds
            // It may just have ended by itself.
            if shouldPlay, let player, !player.isPlaying { player.play() }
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
                shouldPlay = player.play()
                if !shouldPlay { fail(player, String(localized: "macOS couldn’t start the playback.")) }
            } catch {
                reports.failed(error.localizedDescription)
            }
        }
    }

    func pause() {
        lock.withLock {
            guard let player else { return }
            if shouldPlay, !player.isPlaying { hasEnded = true }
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
            // The library may have moved it back meanwhile.
            guard player === self.player, shouldPlay, !player.isPlaying else { return }
            guard isComplete else { return fail(player, String(localized: "The recording is damaged.")) }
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

    private func fail(_ player: AVAudioPlayer, _ reason: String) {
        failedPosition = player.currentTime
        shouldPlay = false
        player.delegate = nil
        self.player = nil
        reports.failed(reason)
    }
}
