import SwiftData
import SwiftUI

@main
struct IELTSExpertApp: App {
    @State private var library: LibraryModel
    @State private var updates: UpdateModel
    @State private var navigator = Navigator()
    private let container: Result<ModelContainer, any Error>

    init() {
        // Remember the language before the settings can change it.
        _ = AppLanguage.launched
        let library = LibraryModel()
        _library = State(initialValue: library)
        _updates = State(initialValue: UpdateModel(
            configuration: .init(
                appVersion: AppConfiguration.version, isOfflineEdition: AppConfiguration.isOfflineEdition, repository: AppConfiguration.repository,
                releaseEndpoint: AppConfiguration.releaseEndpoint, packBaseURL: AppConfiguration.packBaseURL),
            packLibrary: library.online))
        container = Result { try RecordStore.makeContainer() }
    }

    var body: some Scene {
        Window("IELTS Expert", id: "main") {
            Group {
                switch container {
                case .success(let container): RootView().modelContainer(container)
                case .failure(let error):
                    // Never recreate the store automatically, so that the user's records are not wiped.
                    ContentUnavailableView(
                        "Can’t Open Your Records", systemImage: "externaldrive.badge.exclamationmark",
                        description: Text("\(error.localizedDescription)\nYour records are in \(AppConfiguration.supportDirectory.path)"))
                }
            }
            .frame(minWidth: 900, minHeight: 600)
            .environment(library)
            .environment(updates)
            .environment(navigator)
        }
        .defaultSize(width: 1280, height: 820)
        .commands { AppCommands(library: library, updates: updates, navigator: navigator) }

        Settings {
            SettingsView()
                .environment(library)
                .environment(updates)
                .environment(navigator)
        }
    }
}
