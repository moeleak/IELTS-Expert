import SwiftUI

extension FocusedValues {
    @Entry var examRun: ExamRun?
    @Entry var audioPlayer: AudioPlayer?
}

struct AppCommands: Commands {
    let library: LibraryModel
    let updates: UpdateModel
    let navigator: Navigator
    @FocusedValue(\.examRun) private var run
    @FocusedValue(\.audioPlayer) private var audio

    var body: some Commands {
        CommandGroup(after: .appInfo) {
            Button("检查更新…") { Task { await UpdateAlert.check(updates, installedPack: library.content?.reader.manifest.contentVersion) } }
                .disabled(updates.isChecking || navigator.activity != nil)
        }
        CommandGroup(replacing: .newItem) {
            Button("打开题库包…") { library.isChoosingPack = true }
                .keyboardShortcut("o")
                .disabled(navigator.activity != nil)
        }
        CommandMenu("练习") {
            Button("上一题") { run?.session.move(by: -1) }
                .keyboardShortcut("[")
                .disabled(run == nil)
            Button("下一题") { run?.session.move(by: 1) }
                .keyboardShortcut("]")
                .disabled(run == nil)
            Button("标记此题") { if let session = run?.session, let number = session.current { session.toggleFlag(number) } }
                .keyboardShortcut("d")
                .disabled(run == nil || run?.session.isReview == true)
            Divider()
            Button(audio?.isPlaying == true ? "暂停" : "播放") { audio?.toggle() }
                .keyboardShortcut("p")
                .disabled(audio == nil)
            Button("后退 5 秒") { audio?.skip(by: -5) }
                .keyboardShortcut(.leftArrow, modifiers: [.command, .option])
                .disabled(audio == nil)
            Button("前进 5 秒") { audio?.skip(by: 5) }
                .keyboardShortcut(.rightArrow, modifiers: [.command, .option])
                .disabled(audio == nil)
        }
    }
}
