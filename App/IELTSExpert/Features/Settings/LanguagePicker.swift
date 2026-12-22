import AppKit
import SwiftUI

/// The language of the interface. macOS picks one from the system languages unless the user chooses here
/// or in System Settings → Language & Region; both places store the choice under the same key.
enum AppLanguage: String, CaseIterable, Identifiable {
    case system
    case english = "en"
    case simplifiedChinese = "zh-Hans"

    private static let key = "AppleLanguages"
    /// The choice that the running app was started with.
    static let launched = current

    var id: Self { self }

    /// Languages are shown under their own names.
    var label: String {
        switch self {
        case .system: String(localized: "Match System")
        case .english: "English"
        case .simplifiedChinese: "简体中文"
        }
    }

    /// Reads only the settings of this app, so that the system languages count as `system`.
    static var current: Self {
        let domain = Bundle.main.bundleIdentifier.flatMap { UserDefaults.standard.persistentDomain(forName: $0) }
        guard let chosen = (domain?[key] as? [String])?.first else { return .system }
        return allCases.first { $0 != .system && chosen.hasPrefix($0.rawValue) } ?? .system
    }

    func save() {
        if self == .system { UserDefaults.standard.removeObject(forKey: Self.key) } else { UserDefaults.standard.set([rawValue], forKey: Self.key) }
    }

    /// Menus and system panels only change language when the app starts.
    ///
    /// A shell waits until this process is gone before opening the app again, so that two copies never use the same files.
    static func relaunch() {
        let script = #"for _ in $(seq 100); do kill -0 "$0" 2>/dev/null || exec /usr/bin/open -n "$@"; sleep 0.1; done"#
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/sh")
        process.arguments = ["-c", script, "\(ProcessInfo.processInfo.processIdentifier)", Bundle.main.bundlePath, "--args"] + CommandLine.arguments.dropFirst()
        guard (try? process.run()) != nil else { return }
        NSApp.terminate(nil)
    }
}

struct LanguagePicker: View {
    @Environment(Navigator.self) private var navigator
    @State private var language = AppLanguage.current

    var body: some View {
        Picker("Language", selection: $language) { ForEach(AppLanguage.allCases) { Text($0.label).tag($0) } }
            .accessibilityIdentifier("language")
            .onChange(of: language) { language.save() }
            .onAppear { language = .current }
        if language != AppLanguage.launched {
            LabeledContent {
                Button("Restart Now", action: AppLanguage.relaunch).disabled(navigator.activity != nil)
            } label: {
                Text("Restart the app to use this language.")
                if navigator.activity != nil { Text("Finish the current practice first.") }
            }
        }
    }
}
