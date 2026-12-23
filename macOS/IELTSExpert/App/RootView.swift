import SwiftUI
import UniformTypeIdentifiers

extension UTType {
    static let ieltsPack = UTType(exportedAs: "com.ieltsexpert.ieltspack")
}

struct RootView: View {
    @Environment(LibraryModel.self) private var library
    @Environment(UpdateModel.self) private var updates
    @Environment(Navigator.self) private var navigator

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
                if let activity = navigator.activity {
                    ActivityView(activity: activity, content: content).id(activity)
                } else {
                    MainView(content: content)
                }
            }
        }
        #if DEBUG
        .preferredColorScheme(UserDefaults.standard.bool(forKey: "ForceDarkMode") ? .dark : nil)
        #endif
        .task {
            // Its version is only known once the pack is open.
            await library.open()
            await updates.runAutomaticChecks { library.onlinePackVersion }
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
            if library.online != nil, !library.usesOnlinePack { Button("Use the Online Pack") { Task { await library.openOnlinePack() } } }
            UpdateLink()
        }
    }
}
