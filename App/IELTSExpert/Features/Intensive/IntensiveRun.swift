import Foundation
import IELTSPackKit
import Observation

@Observable
final class IntensiveRun {
    let unit: ExamUnit
    let audio: AudioPlayer
    let sentences: [Transcript.Sentence]

    var current: Int?
    var isLooping = false { didSet { updateLoop() } }
    /// 听写：隐藏原文，每次只播放一句。
    var isDictating = false {
        didSet {
            audio.pause()
            if isDictating { isLooping = false }
        }
    }
    var inputs: [Int: String] = [:]
    private(set) var results: [Int: [Dictation.Word]] = [:]

    init(unit: ExamUnit, transcript: Transcript, audio: AudioPlayer) {
        self.unit = unit
        self.audio = audio
        sentences = transcript.sentences
        current = sentences.first?.index
    }

    var currentSentence: Transcript.Sentence? { sentences.first { $0.index == current } }

    func play(_ sentence: Transcript.Sentence, from start: Int? = nil) {
        audio.stopTime = nil
        audio.loop = nil
        current = sentence.index
        audio.seek(to: Double(start ?? sentence.start) / 1000)
        updateLoop()
        if isDictating { audio.stopTime = Self.end(of: sentence) }
        audio.play()
    }

    func toggle() {
        if isDictating, !audio.isPlaying, let currentSentence { play(currentSentence) } else { audio.toggle() }
    }

    func move(by offset: Int) {
        guard let position = sentences.firstIndex(where: { $0.index == current }), sentences.indices.contains(position + offset) else { return }
        play(sentences[position + offset])
    }

    func check(_ sentence: Transcript.Sentence) {
        results[sentence.index] = Dictation.compare(inputs[sentence.index] ?? "", with: sentence.text)
    }

    func retry(_ sentence: Transcript.Sentence) {
        results[sentence.index] = nil
        play(sentence)
    }

    private func updateLoop() {
        audio.loop = isLooping ? currentSentence.map { Double($0.start) / 1000...Self.end(of: $0) } : nil
    }

    /// 句尾多留一点，避免截断最后一个音。
    private static func end(of sentence: Transcript.Sentence) -> TimeInterval { Double(max(sentence.end, sentence.start + 200)) / 1000 + 0.15 }
}
