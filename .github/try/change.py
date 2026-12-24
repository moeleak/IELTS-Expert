# change.py <variant>...: changes the code for one experiment
import sys
def sub(p, reps):
    s = open(p).read()
    for a, b in reps:
        assert s.count(a) == 1, (p, s.count(a), a)
        s = s.replace(a, b)
    open(p, 'w').write(s)
shared = 'macOS/IELTSExpert/Features/Shared/SidePanel.swift'
for name in sys.argv[1:]:
    if name == 'probe':
        sub(shared, [
            ('import SwiftUI\n', 'import SwiftUI\nimport os\n\nfunc probe(_ text: String) { Logger(subsystem: "probe", category: "probe").notice("\\(text, privacy: .public)") }\n'),
            ('maxWidth: .infinity, maxHeight: .infinity)\n    }\n}', '''maxWidth: .infinity, maxHeight: .infinity)
            .onGeometryChange(for: Double.self) { $0.size.width } action: { probe("pane \\(Int(ideal)) is \\($0)") }
            .onChange(of: isBesidePanel, initial: true) { probe("pane \\(Int(ideal)) beside panel: \\(isBesidePanel)") }
            .onAppear { probe("pane \\(Int(ideal)) appears") }
            .onDisappear { probe("pane \\(Int(ideal)) disappears") }
    }
}'''),
            ('action: { available = $0 }', 'action: { available = $0; probe("window is \\($0)") }\n        .onChange(of: isPresented, initial: true) { probe("panel: \\(isPresented)") }'),
        ])
    elif name == 'tracker':
        sub('macOS/IELTSExpert/Features/Review/TranscriptPane.swift', [
            ('    let run: ExamRun\n    let transcript: Transcript\n', '    @State private var playing: Int?\n    let run: ExamRun\n    let transcript: Transcript\n'),
            ('run.currentSentence == sentence.index', 'playing == sentence.index'),
            ('        .background(.background)\n        .accessibilityIdentifier("transcript")', '        .background { Color.clear.onChange(of: run.currentSentence, initial: true) { _, index in playing = index } }\n        .background(.background)\n        .accessibilityIdentifier("transcript")'),
        ])
    elif name == 'paths':
        sub('macOS/IELTSExpert/App/ActivityView.swift', [
            ('    private let activity: Activity\n', '    @State private var paths: [String]?\n    private let activity: Activity\n'),
            ('        self.activity = activity\n', '        _paths = State(initialValue: practice.paths(for: activity))\n        self.activity = activity\n'),
            ('if let paths = practice.paths(for: activity) {', 'if let paths {'),
        ])
