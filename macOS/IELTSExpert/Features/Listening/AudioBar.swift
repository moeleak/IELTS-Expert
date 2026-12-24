import IELTSCore
import SwiftUI

struct AudioBar: View {
    private static let rates = audioRates()

    let audio: AudioPlayer
    /// A mock exam plays once, without any controls. Nil in a practice.
    var mock: ExamRun?

    var body: some View {
        Group {
            if let error = audio.error { failure(error) } else if let mock { locked(mock) } else { controls }
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 10)
    }

    private func failure(_ error: String) -> some View {
        HStack(spacing: 12) {
            Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.red)
            Text("Can’t play the audio: \(error)").lineLimit(1).help(error)
            Spacer(minLength: 0)
            // The clock of a mock exam has stopped together with its recording, so both have to start again.
            Button("Try Again") { if let mock { mock.play() } else { audio.toggle() } }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("audio-failure")
    }

    private func locked(_ mock: ExamRun) -> some View {
        HStack(spacing: 12) {
            Image(systemName: audio.isPlaying ? "speaker.wave.2.fill" : "speaker.slash")
                .foregroundStyle(audio.isPlaying ? AnyShapeStyle(.tint) : AnyShapeStyle(.secondary))
            Text(mock.recordingStatus)
            ProgressView(value: min(audio.currentTime, audio.duration), total: max(audio.duration, 0.1))
        }
        .accessibilityIdentifier("mock-audio")
    }

    private var controls: some View {
        HStack(spacing: 14) {
            Button("Back 5 Seconds", systemImage: "gobackward.5") { audio.skip(by: -5) }
            Button(audio.isPlaying ? "Pause" : "Play", systemImage: audio.isPlaying ? "pause.fill" : "play.fill") { audio.toggle() }
                .font(.title2)
                .frame(width: 28)
                .accessibilityIdentifier("play-pause")
            Button("Forward 5 Seconds", systemImage: "goforward.5") { audio.skip(by: 5) }
            Text(audio.currentTime.clock).font(.callout.monospacedDigit()).frame(width: 52, alignment: .trailing)
            Slider(value: Binding(get: { min(audio.currentTime, audio.duration) }, set: { audio.seek(to: $0) }), in: 0...max(audio.duration, 0.1)) {
                Text("Playback position")
            }
            .labelsHidden()
            Text(audio.duration.clock).font(.callout.monospacedDigit()).foregroundStyle(.secondary).frame(width: 52, alignment: .leading)
            Picker("Speed", selection: Binding(get: { audio.rate }, set: { audio.rate = $0 })) {
                ForEach(Self.rates, id: \.self) { Text("\($0.formatted())×").tag($0) }
            }
            .labelsHidden()
            .fixedSize()
        }
        .labelStyle(.iconOnly)
        .buttonStyle(.borderless)
    }
}
