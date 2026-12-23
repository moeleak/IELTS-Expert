import AppKit
import SwiftUI

/// The bottom of the sidebar: update notices and download progress.
struct SidebarStatus: View {
    @Environment(LibraryModel.self) private var library
    @Environment(UpdateModel.self) private var updates
    @State private var isShowingUpdate = false

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if updates.appUpdate != nil || updates.packUpdate != nil {
                Button { isShowingUpdate = true } label: {
                    Label(updates.appUpdate == nil ? "Pack Update Available" : "Update Available", systemImage: "arrow.down.circle.fill")
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                .buttonStyle(.bordered)
                .tint(.accentColor)
                .accessibilityIdentifier("update-banner")
                .popover(isPresented: $isShowingUpdate, arrowEdge: .trailing) { UpdateDetails(isPresented: $isShowingUpdate) }
            }
            switch library.fullDownload {
            case .idle: EmptyView()
            case .running(let progress):
                ProgressView(value: progress.fraction) {
                    HStack {
                        Text("Download Everything")
                        Spacer()
                        Button("Pause", systemImage: "pause.fill") { library.pauseFullDownload() }
                            .labelStyle(.iconOnly).buttonStyle(.borderless)
                    }
                } currentValueLabel: {
                    Text("\(progress.received.formattedSize) / \(progress.total.formattedSize)").monospacedDigit()
                }
                .font(.caption)
            case .paused(let message):
                HStack {
                    Text(message ?? String(localized: "Download paused")).font(.caption).foregroundStyle(message == nil ? Color.secondary : .red)
                    Spacer()
                    Button("Continue") { library.startFullDownload() }.controlSize(.small)
                }
            }
        }
        .padding(12)
    }
}

/// For the pages without a sidebar. A new pack may need a newer app before it can be opened.
struct UpdateLink: View {
    @Environment(UpdateModel.self) private var updates

    var body: some View {
        if let update = updates.appUpdate { Link("Download IELTS Expert \(update.version)", destination: update.installer) }
    }
}

private struct UpdateDetails: View {
    @Environment(LibraryModel.self) private var library
    @Environment(UpdateModel.self) private var updates
    @Environment(\.openURL) private var openURL
    @Binding var isPresented: Bool
    @State private var isInstalling = false
    @State private var error: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            if let update = updates.appUpdate {
                VStack(alignment: .leading, spacing: 8) {
                    Text("IELTS Expert \(update.version)").font(.headline)
                    if !update.notes.isEmpty {
                        ScrollView { Text(notes(update.notes)).frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled) }
                            .frame(maxHeight: 220)
                    }
                    Group {
                        if AppConfiguration.isOfflineEdition {
                            Text("The download page opens in your browser. Put all files of the offline edition into one folder and open the one that ends in .dmg. Then drag the new version into Applications to replace this one. Your records are kept.")
                        } else {
                            Text("The installer is downloaded in your browser. Drag the new version into Applications to replace this one. Your records are kept.")
                        }
                    }
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    HStack {
                        Button("Skip This Version") {
                            updates.skip(update)
                            isPresented = updates.packUpdate != nil
                        }
                        Spacer()
                        Button("Later") { isPresented = false }
                        Button("Download") {
                            openURL(update.installer)
                            isPresented = false
                        }
                        .buttonStyle(.borderedProminent)
                    }
                }
            }
            if updates.appUpdate != nil, updates.packUpdate != nil { Divider() }
            if let update = updates.packUpdate {
                VStack(alignment: .leading, spacing: 8) {
                    Text("Question Pack \(update.release.version)").font(.headline)
                    if update.requiresAppUpdate {
                        Text("This pack needs version \(update.release.minimumAppVersion) of the app or later. Update the app first.").foregroundStyle(.secondary)
                    } else {
                        Text("Only changed content is downloaded. You can keep using the current pack until the update is ready.").font(.caption).foregroundStyle(.secondary)
                        if let error { Text(error).foregroundStyle(.red) }
                        HStack {
                            Spacer()
                            if isInstalling { ProgressView().controlSize(.small) }
                            Button("Update Pack") { install(update) }.disabled(isInstalling)
                        }
                    }
                }
            }
        }
        .padding(16)
        .frame(width: 380)
    }

    private func notes(_ markdown: String) -> AttributedString {
        (try? AttributedString(markdown: markdown, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace))) ?? AttributedString(markdown)
    }

    private func install(_ update: UpdateModel.PackUpdate) {
        isInstalling = true
        error = nil
        Task {
            do {
                try await library.install(update.release)
                updates.packInstalled()
                isPresented = false
            } catch { self.error = error.localizedDescription }
            isInstalling = false
        }
    }
}

/// The result of a manual check from the menu.
enum UpdateAlert {
    static func check(_ updates: UpdateModel, installedPack: String?) async {
        let alert = NSAlert()
        var installer: URL?
        switch await updates.checkManually(installedPack: installedPack) {
        case .upToDate:
            alert.messageText = String(localized: "You’re Up to Date")
            alert.informativeText = "IELTS Expert \(AppConfiguration.version)"
        case .found:
            alert.messageText = String(localized: "An Update Is Available")
            alert.informativeText = String(localized: "See what’s new at the bottom of the sidebar in the main window.")
            if let update = updates.appUpdate {
                // There is no sidebar without an open pack, so offer the download here too.
                alert.informativeText = "IELTS Expert \(update.version)"
                alert.addButton(withTitle: String(localized: "Download"))
                alert.addButton(withTitle: String(localized: "Later"))
                installer = update.installer
            }
        case .failed(let message):
            alert.alertStyle = .warning
            alert.messageText = String(localized: "Can’t Check for Updates")
            alert.informativeText = message
        }
        if alert.runModal() == .alertFirstButtonReturn, let installer { NSWorkspace.shared.open(installer) }
    }
}
