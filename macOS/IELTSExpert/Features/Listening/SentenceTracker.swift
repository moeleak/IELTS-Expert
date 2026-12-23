import IELTSPackKit
import SwiftUI

extension [Transcript.Sentence] {
    /// The sentence playing at a given moment; a pause belongs to the sentence before it.
    func index(at time: TimeInterval) -> Int? { last { Double($0.start) <= time * 1000 }?.index }
}

/// Updates the binding only when a new sentence starts, so that the list isn't refreshed by every tick.
struct SentenceTracker: View {
    let audio: AudioPlayer
    let sentences: [Transcript.Sentence]
    @Binding var current: Int?

    var body: some View {
        Color.clear.onChange(of: sentences.index(at: audio.currentTime), initial: true) { _, index in current = index }
    }
}
