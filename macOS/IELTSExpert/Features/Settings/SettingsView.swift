import AppKit
import IELTSCore
import SwiftUI

struct SettingsView: View {
    var body: some View {
        TabView {
            Tab("General", systemImage: "gearshape") { GeneralSettings() }
            Tab("Appearance", systemImage: "paintbrush") { AppearanceSettings() }
            Tab("Question Pack", systemImage: "shippingbox") { PackSettings() }
        }
        .frame(width: 520)
        .scenePadding()
    }
}

private struct GeneralSettings: View {
    @AppStorage(SavedPreferences.checksForUpdatesKey) private var checksForUpdates = true
    @AppStorage(AppInstaller.automaticKey) private var installsUpdates = false

    var body: some View {
        Form {
            LanguagePicker()
            Toggle("Check for updates automatically", isOn: $checksForUpdates)
            Toggle("Install app updates on quit", isOn: Binding(get: { checksForUpdates && installsUpdates }, set: { installsUpdates = $0 }))
                .disabled(!checksForUpdates)
            Text("Checks at launch and every 24 hours. If installation on quit is enabled, app updates download in the background. Your practice is never interrupted.")
                .font(.caption).foregroundStyle(.secondary)
            LabeledContent("Version", value: AppConfiguration.isOfflineEdition ? String(localized: "\(AppConfiguration.version) (Offline)") : AppConfiguration.version)
            LabeledContent("Practice Records") { Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([AppConfiguration.supportDirectory]) } }
        }
        .formStyle(.grouped)
    }
}

private struct PackSettings: View {
    @Environment(LibraryModel.self) private var library
    @Environment(Navigator.self) private var navigator
    @State private var isConfirmingClear = false

    var body: some View {
        Form {
            if let manifest = library.content?.manifest {
                LabeledContent("Question Pack", value: manifest.title)
                LabeledContent("Version", value: manifest.contentVersion)
                LabeledContent("Contents", value: String(localized: "Listening \(manifest.counts.listening), Reading \(manifest.counts.reading), Writing \(manifest.counts.writing), Spelling \(manifest.counts.spelling), Recall \(manifest.counts.recall)"))
            } else {
                Text("No question pack is open.")
            }
            if library.canChoosePack {
                source
                if library.usesOnlinePack { online }
            } else {
                Text("The offline edition always uses its built-in question pack.").font(.caption).foregroundStyle(.secondary)
            }
        }
        .formStyle(.grouped)
        .confirmationDialog("Clear downloaded content?", isPresented: $isConfirmingClear) {
            Button("Clear", role: .destructive) { Task { await library.clearDownloads() } }
        } message: {
            Text("Your records, notes and essays are kept. Exercises will have to be downloaded again.")
        }
    }

    @ViewBuilder
    private var source: some View {
        Section {
            if library.hasOnlinePack {
                LabeledContent("Online Pack") {
                    if library.usesOnlinePack { Text("In Use") } else { Button("Use") { Task { await library.openOnlinePack() } } }
                }
            }
            LabeledContent("File on This Mac") {
                if let pack = library.customPack { Text(pack.lastPathComponent).lineLimit(1).truncationMode(.middle).help(pack.path) }
                Button("Choose…") { library.isChoosingPack = true }.accessibilityIdentifier("choose-pack")
            }
        } footer: {
            if navigator.activity != nil { Text("Finish the current practice before opening another question pack.").foregroundStyle(.secondary) }
        }
        .disabled(navigator.activity != nil)
    }

    @ViewBuilder
    private var online: some View {
        LabeledContent("Downloaded", value: library.isStreaming ? library.downloadedBytes.formattedSize : String(localized: "Everything, available offline"))
        if library.isStreaming {
            switch library.fullDownload {
            case .running(let progress):
                LabeledContent("Download All") {
                    HStack {
                        ProgressView(value: progress.fraction())
                        Button("Pause") { library.pauseFullDownload() }
                    }
                }
            case .idle: Button("Download Everything (\(library.missingBytes.formattedSize) left)") { library.startFullDownload() }
            case .paused(let message):
                if let message { Text(message).foregroundStyle(.red) }
                Button("Resume Download (\(library.missingBytes.formattedSize) left)") { library.startFullDownload() }
            }
        }
        Button("Clear Downloaded Content…", role: .destructive) { isConfirmingClear = true }.disabled(navigator.activity != nil)
    }
}
