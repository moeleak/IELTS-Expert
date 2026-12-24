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
    elif name == 'log':
        import re
        sub('macOS/Core/Sources/IELTSCore/SyncGroup.swift', [
            ('@_exported import IELTSCoreBindings\n', '@_exported import IELTSCoreBindings\nimport os\n\nfunc note(_ text: String) { Logger(subsystem: "probe", category: "probe").notice("\\(text, privacy: .public)") }\n'),
            ('if self[keyPath: property] != value { self', 'if self[keyPath: property] != value { note("set \\(property)"); self'),
        ])
        sub('macOS/Core/Sources/IELTSCore/Relay.swift', [('            target?.sync()\n', '            note("relay \\(String(describing: target))")\n            target?.sync()\n')])
        sub('macOS/Core/Sources/IELTSCore/ExamRun.swift', [('            group.change { core.tick() }\n', '            note("tick")\n            group.change { core.tick() }\n            note("ticked")\n')])
    elif name == 'views':
        for f, name in [('Features/Exam/ExamScreen.swift', 'struct ExamScreen: View'), ('Features/Exam/ExamScreen.swift', 'private struct NativeExamView: View'), ('App/ActivityView.swift', 'struct ActivityView: View'),
                        ('App/RootView.swift', 'struct RootView: View'), ('Features/Review/TranscriptPane.swift', 'struct TranscriptPane: View'), ('Features/Review/ExplanationPanel.swift', 'struct ExplanationPanel: View')]:
            f = 'macOS/IELTSExpert/' + f
            s = open(f).read()
            i = s.index(name); j = s.index('    var body: some View {\n', i) + len('    var body: some View {\n')
            s = s[:j] + '        let _ = Self._logChanges()\n' + s[j:]
            # An explicit return is not needed in a view builder.
            open(f, 'w').write(s)
    elif name == 'noclock':
        sub('macOS/Core/Sources/IELTSCore/ExamRun.swift', [('        while !Task.isCancelled {\n', '        while !Task.isCancelled, !session.isReview {\n')])
