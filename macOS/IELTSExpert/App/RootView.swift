import IELTSCore
import SwiftUI
import UniformTypeIdentifiers

extension UTType {
    static let ieltsPack = UTType(exportedAs: "com.ieltsexpert.ieltspack")
}

struct RootView: View {
    @Environment(LibraryModel.self) private var library
    @Environment(UpdateModel.self) private var updates
    @Environment(AppInstaller.self) private var installer
    @AppStorage(SavedPreferences.checksForUpdatesKey) private var checksForUpdates = true
    @AppStorage(AppInstaller.automaticKey) private var installsUpdates = false
    @Environment(Navigator.self) private var navigator
    @State private var practices = Practices()
    let records: RecordDatabase

    private var automaticUpdate: String? {
        guard checksForUpdates, installsUpdates, !updates.isChecking, navigator.activity == nil, !library.isInstalling else { return nil }
        return updates.appUpdate?.version
    }

    var body: some View {
        @Bindable var library = library
        Group {
            switch library.phase {
            case .opening:
                ProgressView(library.usesOnlinePack ? "Connecting to question pack…" : "Opening question pack…")
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            case .choosing: PackChooser()
            case .failed(let message): failure(message)
            case .ready(let content):
                let practice = practices.practice(with: content, in: records)
                if let activity = navigator.activity {
                    ActivityView(activity: activity, practice: practice).id(activity)
                } else {
                    MainView(practice: practice)
                }
            }
        }
        #if DEBUG
        .preferredColorScheme(UserDefaults.standard.bool(forKey: "ForceDarkMode") ? .dark : nil)
        #endif
        .task {
            // The pack is still open when the window comes back.
            if library.content == nil { await library.open() }
            updates.startAutomaticChecks()
        }
        .onChange(of: automaticUpdate, initial: true) {
            if automaticUpdate != nil { installer.install(automatically: true) }
        }
        .onOpenURL { open($0) }
        .dropDestination(for: URL.self) { urls, _ in
            guard library.canChoosePack, navigator.activity == nil, let url = urls.first(where: { $0.pathExtension == "ieltspack" }) else { return false }
            open(url)
            return true
        }
        .fileImporter(isPresented: $library.isChoosingPack, allowedContentTypes: [.ieltsPack]) { result in
            switch result {
            case .success(let url): open(url)
            case .failure(let error): library.alert = error.localizedDescription
            }
        }
        .alert("Notice", isPresented: Binding(get: { library.alert != nil }, set: { if !$0 { library.alert = nil } })) {
            Button("OK") {}
        } message: {
            Text(library.alert ?? "")
        }
        .overlay(alignment: .top) { if let message = records.failure { recordFailure(message) } }
    }

    /// An alert would interrupt an exam.
    private func recordFailure(_ message: String) -> some View {
        HStack(spacing: 12) {
            Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.yellow)
            Text(message).textSelection(.enabled)
            Button("Close", systemImage: "xmark") { records.failure = nil }.labelStyle(.iconOnly).buttonStyle(.borderless)
        }
        .padding(12)
        .floatingSurface()
        .padding(12)
        .frame(maxWidth: 640)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("record-failure")
    }

    private func open(_ url: URL) {
        guard navigator.activity == nil else {
            library.alert = String(localized: "Finish the current practice before opening another question pack.")
            return
        }
        Task {
            await library.openCustomPack(url)
            // Updates are only offered for the online pack.
            if library.customPack != nil { updates.packInstalled() }
        }
    }

    private func failure(_ message: String) -> some View {
        ContentUnavailableView {
            Label("Can’t Open Question Pack", systemImage: "shippingbox")
        } description: {
            Text(message)
        } actions: {
            Button("Try Again") { Task { await library.open() } }.buttonStyle(.borderedProminent)
            if library.canChoosePack { Button("Choose a File…") { library.isChoosingPack = true } }
            if library.hasOnlinePack, !library.usesOnlinePack { Button("Use the Online Pack") { Task { await library.openOnlinePack() } } }
            if AppConfiguration.offlinePack.isUpdate, let repository = Bundle.main.object(forInfoDictionaryKey: "GitHubRepository") as? String,
               let downloads = URL(string: "https://github.com/\(repository)/releases/latest") {
                Link("Download the Full Offline Edition", destination: downloads)
            }
            UpdateLink()
        }
    }
}

/// Keeps the lists of records that were already read as long as the same pack is open.
private final class Practices {
    private var current: Practice?

    func practice(with content: LibraryContent, in records: RecordDatabase) -> Practice {
        if let current, current.content == content { return current }
        let practice = Practice(content: content, store: RecordStore(database: records, packID: content.packID), outputs: SystemAudio())
        current = practice
        return practice
    }
}
