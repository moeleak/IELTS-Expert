import AVFoundation
import Observation
import UniformTypeIdentifiers

/// 依次播放一段或多段音频。练习只有一段；模考为开场、各 Part 和结束。
@Observable
final class AudioPlayer: NSObject, AVAudioPlayerDelegate {
    struct Track {
        var data: Data
        /// 包内路径，扩展名用来说明音频格式。
        var path: String
        /// 对应的单元，开场和结束音频为 nil。
        var unitIndex: Int?
    }

    private(set) var trackIndex = 0
    private(set) var currentTime: TimeInterval = 0
    private(set) var isPlaying = false
    /// 循环播放的区间，用于单句循环。
    var loop: ClosedRange<TimeInterval>?
    /// 播放到此处自动暂停，用于听写时只播一句。
    @ObservationIgnored var stopTime: TimeInterval?
    var rate: Float = 1 {
        didSet { players.forEach { $0.rate = rate } }
    }

    @ObservationIgnored private let players: [AVAudioPlayer]
    @ObservationIgnored let unitIndices: [Int?]
    @ObservationIgnored private var ticker: Task<Void, Never>?

    init(tracks: [Track]) throws {
        players = try tracks.map { track in
            let type = UTType(filenameExtension: (track.path as NSString).pathExtension)
            let player = try AVAudioPlayer(data: track.data, fileTypeHint: type?.identifier)
            player.enableRate = true
            player.prepareToPlay()
            return player
        }
        unitIndices = tracks.map(\.unitIndex)
        super.init()
        players.forEach { $0.delegate = self }
    }

    private var player: AVAudioPlayer { players[trackIndex] }
    var duration: TimeInterval { player.duration }
    var totalDuration: TimeInterval { players.reduce(0) { $0 + $1.duration } }
    var currentUnit: Int? { unitIndices[trackIndex] }

    func play() {
        guard !isPlaying else { return }
        if currentTime >= duration - 0.05 { seek(to: 0) }
        isPlaying = player.play()
        if isPlaying { startTicker() }
    }

    func pause() {
        player.pause()
        isPlaying = false
        ticker?.cancel()
        currentTime = player.currentTime
    }

    func toggle() { isPlaying ? pause() : play() }

    func seek(to time: TimeInterval) {
        player.currentTime = min(max(0, time), duration)
        currentTime = player.currentTime
    }

    func skip(by seconds: TimeInterval) { seek(to: currentTime + seconds) }

    /// 切换到某个单元的音频，已在该单元时不变。
    func select(unit index: Int) {
        guard let track = unitIndices.firstIndex(of: index), track != trackIndex else { return }
        pause()
        loop = nil
        trackIndex = track
        seek(to: 0)
    }

    /// 按整段播放顺序定位，用于恢复中断的模考。
    func seekOverall(to offset: TimeInterval) {
        var rest = offset
        for (index, player) in players.enumerated() {
            if rest < player.duration || index == players.count - 1 {
                trackIndex = index
                seek(to: rest)
                return
            }
            rest -= player.duration
        }
    }

    private func startTicker() {
        ticker?.cancel()
        ticker = Task { [weak self] in
            while !Task.isCancelled {
                guard let self, self.isPlaying else { return }
                self.currentTime = self.player.currentTime
                if let stop = self.stopTime, self.currentTime >= stop {
                    self.stopTime = nil
                    self.pause()
                    return
                }
                if let loop = self.loop, self.currentTime >= loop.upperBound { self.seek(to: loop.lowerBound) }
                try? await Task.sleep(for: .milliseconds(30))
            }
        }
    }

    nonisolated func audioPlayerDidFinishPlaying(_ player: AVAudioPlayer, successfully flag: Bool) {
        Task { @MainActor in self.finishTrack() }
    }

    private func finishTrack() {
        if let loop {
            seek(to: loop.lowerBound)
            player.play()
            return
        }
        ticker?.cancel()
        isPlaying = false
        guard trackIndex + 1 < players.count, !stopsAfterTrack else {
            currentTime = duration
            return
        }
        trackIndex += 1
        seek(to: 0)
        play()
    }

    /// 复盘整套模考时，每段播完即停，不自动进入下一段。
    @ObservationIgnored var stopsAfterTrack = false
}
