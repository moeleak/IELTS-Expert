import AppKit
import IELTSCore
import SwiftUI

@main
struct IELTSExpertApp: App {
    @State private var library: LibraryModel
    @State private var updates: UpdateModel
    @State private var navigator: Navigator
    @State private var installer: AppInstaller
    private let records: Result<RecordDatabase, any Error>

    init() {
        // Remember the language before the settings can change it.
        _ = AppLanguage.launched
        AppConfiguration.setLibraryLanguage()
        let configuration = AppConfiguration.library
        let preferences = SavedPreferences()
        let fetcher = HttpFetcher(appVersion: AppConfiguration.version, proxies: SystemProxies())
        let library = LibraryModel(configuration: configuration, fetcher: fetcher, preferences: preferences, disk: SystemDiskSpace())
        let updates = UpdateModel(configuration: configuration, library: library, fetcher: fetcher, preferences: preferences)
        let navigator = Navigator()
        let records = Result { try RecordDatabase(path: configuration.records()) }
        if case .success(let database) = records { library.alert = EarlierRecords.takeOver(from: AppConfiguration.supportDirectory, into: database) }
        _library = State(initialValue: library)
        _updates = State(initialValue: updates)
        _navigator = State(initialValue: navigator)
        _installer = State(initialValue: AppInstaller(navigator: navigator, library: library, updates: updates))
        self.records = records

        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.willSleepNotification, object: nil, queue: nil) { _ in
            MainActor.assumeIsolated { navigator.exercise?.save() }
        }
        NotificationCenter.default.addObserver(forName: NSApplication.willTerminateNotification, object: nil, queue: nil) { _ in
            MainActor.assumeIsolated {
                navigator.exercise?.close()
                updates.stopAutomaticChecks()
                library.close()
                try? records.get().close()
            }
        }
    }

    var body: some Scene {
        Window("IELTS Expert", id: "main") {
            Group {
                switch records {
                case .success(let database): RootView(records: database)
                case .failure(let error):
                    // Never recreate the file automatically, so that the user's records are not wiped.
                    ContentUnavailableView(
                        "Can’t Open Your Records", systemImage: "externaldrive.badge.exclamationmark",
                        description: Text("\(error.localizedDescription)\nYour records are in \(AppConfiguration.supportDirectory.path)"))
                }
            }
            .frame(minWidth: 900, minHeight: 600)
            .environment(library)
            .environment(updates)
            .environment(installer)
            .environment(navigator)
        }
        .defaultSize(width: 1280, height: 820)
        .commands { AppCommands(library: library, updates: updates, installer: installer, navigator: navigator) }

        Settings {
            SettingsView()
                .environment(library)
                .environment(updates)
                .environment(navigator)
        }
    }
}
