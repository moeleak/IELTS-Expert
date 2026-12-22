import AppKit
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
    @Environment(UpdateModel.self) private var updates

    var body: some View {
        @Bindable var updates = updates
        Form {
            LanguagePicker()
            Toggle("Check for updates automatically", isOn: $updates.checksAutomatically)
            Text("Checks at launch and every 24 hours. Never interrupts a practice and never installs anything by itself.").font(.caption).foregroundStyle(.secondary)
            LabeledContent("Version", value: AppConfiguration.isOfflineEdition ? String(localized: "\(AppConfiguration.version) (Offline)") : String(localized: "\(AppConfiguration.version) (Online)"))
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
            if let manifest = library.content?.reader.manifest {
                LabeledContent("Question Pack", value: manifest.title)
                LabeledContent("Version", value: manifest.contentVersion)
                LabeledContent("Contents", value: String(localized: "Listening \(manifest.counts.listening), Reading \(manifest.counts.reading), Writing \(manifest.counts.writing), Spelling \(manifest.counts.spelling), Recall \(manifest.counts.recall)"))
            } else {
                Text("No question pack is open.")
            }
            if let pack = library.customPack {
                LabeledContent("Current File", value: pack.lastPathComponent)
                Button("Switch to Default Pack") { Task { await library.useDefaultPack() } }.disabled(navigator.activity != nil)
            } else if library.online != nil {
                online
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
    private var online: some View {
        LabeledContent("Downloaded", value: library.isStreaming ? library.downloadedBytes.formattedSize : String(localized: "Everything, available offline"))
        if library.isStreaming {
            switch library.fullDownload {
            case .running(let progress):
                LabeledContent("Download All") {
                    HStack {
                        ProgressView(value: progress.fraction)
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
