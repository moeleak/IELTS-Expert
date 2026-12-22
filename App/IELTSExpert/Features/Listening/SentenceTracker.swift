import IELTSPackKit
import SwiftUI

extension [Transcript.Sentence] {
    /// 某一时刻正在播放的句子，句间停顿算作前一句。
    func index(at time: TimeInterval) -> Int? { last { Double($0.start) <= time * 1000 }?.index }
}

/// 只在播放到新句子时更新绑定，避免整个列表随播放进度刷新。
struct SentenceTracker: View {
    let audio: AudioPlayer
    let sentences: [Transcript.Sentence]
    @Binding var current: Int?

    var body: some View {
        Color.clear.onChange(of: sentences.index(at: audio.currentTime), initial: true) { _, index in current = index }
    }
}
