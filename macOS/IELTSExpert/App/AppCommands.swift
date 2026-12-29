import IELTSCore
import SwiftUI

extension FocusedValues {
    @Entry var examRun: ExamRun?
    @Entry var audioPlayer: AudioPlayer?
}

struct AppCommands: Commands {
    let library: LibraryModel
    let updates: UpdateModel
    let installer: AppInstaller
    let navigator: Navigator
    @FocusedValue(\.examRun) private var run
    @FocusedValue(\.audioPlayer) private var audio
    @FocusedValue(\.isComputerExam) private var isComputerExam
    @AppStorage(TextSize.key) private var textSize = TextSize.standard
    @AppStorage(ExamTextSize.key) private var examTextSize = ExamTextSize.regular

    var body: some Commands {
        SidebarCommands()
        CommandGroup(after: .appInfo) {
            Button("Check for Updates…") { Task { await UpdateAlert.check(updates, installer: installer) } }
                .disabled(updates.isChecking || !installer.canInstall)
        }
        CommandGroup(replacing: .newItem) {
            if library.canChoosePack {
                Button("Open Question Pack…") { library.isChoosingPack = true }
                    .keyboardShortcut("o")
                    .disabled(navigator.activity != nil)
            }
        }
        CommandGroup(before: .toolbar) {
            Button("Make Text Bigger") { resize(by: 1) }.keyboardShortcut("+")
            Button("Make Text Smaller") { resize(by: -1) }.keyboardShortcut("-")
            Button("Actual Text Size") { if isComputerExam == true { examTextSize = .regular } else { textSize = TextSize.standard } }.keyboardShortcut("0")
            Divider()
        }
        CommandMenu("Practice") {
            Button("Previous Question") { run?.session.move(by: -1) }
                .keyboardShortcut("[")
                .disabled(run == nil)
            Button("Next Question") { run?.session.move(by: 1) }
                .keyboardShortcut("]")
                .disabled(run == nil)
            Button("Flag Question") { if let session = run?.session, let number = session.current { session.toggleFlag(number) } }
                .keyboardShortcut("d")
                .disabled(run == nil || run?.session.isReview == true)
            Divider()
            Button(audio?.isPlaying == true ? "Pause" : "Play") { audio?.toggle() }
                .keyboardShortcut("p")
                .disabled(audio == nil)
            Button("Back 5 Seconds") { audio?.skip(by: -5) }
                .keyboardShortcut(.leftArrow, modifiers: [.command, .option])
                .disabled(audio == nil)
            Button("Forward 5 Seconds") { audio?.skip(by: 5) }
                .keyboardShortcut(.rightArrow, modifiers: [.command, .option])
                .disabled(audio == nil)
        }
    }

    /// The exam style has only three sizes, stored separately from the native text size.
    private func resize(by offset: Int) {
        if isComputerExam == true { examTextSize = examTextSize.stepped(by: offset) } else { textSize = TextSize.stepped(textSize, by: Double(offset)) }
    }
}
