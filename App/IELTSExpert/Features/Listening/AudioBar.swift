import SwiftUI

struct AudioBar: View {
    static let rates: [Float] = [0.5, 0.75, 0.9, 1, 1.1, 1.25, 1.5, 2]

    let audio: AudioPlayer
    /// A mock exam plays once, without any controls.
    let isLocked: Bool

    var body: some View {
        Group {
            if isLocked { locked } else { controls }
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 10)
    }

    private var locked: some View {
        HStack(spacing: 12) {
            Image(systemName: audio.isPlaying ? "speaker.wave.2.fill" : "speaker.slash")
                .foregroundStyle(audio.isPlaying ? AnyShapeStyle(.tint) : AnyShapeStyle(.secondary))
            Text(audio.isPlaying ? audio.currentUnit.map { "正在播放 Part \($0 + 1)" } ?? "正在播放考试说明" : "录音已结束，请检查答案")
            ProgressView(value: min(audio.currentTime, audio.duration), total: max(audio.duration, 0.1))
        }
        .accessibilityIdentifier("mock-audio")
    }

    private var controls: some View {
        HStack(spacing: 14) {
            Button("后退 5 秒", systemImage: "gobackward.5") { audio.skip(by: -5) }
            Button(audio.isPlaying ? "暂停" : "播放", systemImage: audio.isPlaying ? "pause.fill" : "play.fill") { audio.toggle() }
                .font(.title2)
                .frame(width: 28)
                .accessibilityIdentifier("play-pause")
            Button("前进 5 秒", systemImage: "goforward.5") { audio.skip(by: 5) }
            Text(audio.currentTime.clock).font(.callout.monospacedDigit()).frame(width: 52, alignment: .trailing)
            Slider(value: Binding(get: { min(audio.currentTime, audio.duration) }, set: { audio.seek(to: $0) }), in: 0...max(audio.duration, 0.1)) {
                Text("播放进度")
            }
            .labelsHidden()
            Text(audio.duration.clock).font(.callout.monospacedDigit()).foregroundStyle(.secondary).frame(width: 52, alignment: .leading)
            Picker("速度", selection: Binding(get: { audio.rate }, set: { audio.rate = $0 })) {
                ForEach(Self.rates, id: \.self) { Text("\($0.formatted())×").tag($0) }
            }
            .labelsHidden()
            .fixedSize()
        }
        .labelStyle(.iconOnly)
        .buttonStyle(.borderless)
    }
}
