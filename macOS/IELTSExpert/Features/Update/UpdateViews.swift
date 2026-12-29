import AppKit
import IELTSCore
import SwiftUI

/// The bottom of the sidebar: update notices and download progress.
struct SidebarStatus: View {
    @Environment(LibraryModel.self) private var library
    @Environment(UpdateModel.self) private var updates
    @Environment(AppInstaller.self) private var installer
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
            if installer.isBusy {
                ProgressView("Preparing the app update…").controlSize(.small)
            } else if installer.isReady {
                Text("The update will install when you quit.").font(.caption)
            }
            switch library.fullDownload {
            case .idle: EmptyView()
            case .running(let progress):
                ProgressView(value: progress.fraction()) {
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
    @Environment(AppInstaller.self) private var installer

    var body: some View {
        if installer.isReady {
            Button("Restart to Update") { installer.restart() }.disabled(!installer.canInstall)
        } else if let update = updates.appUpdate {
            Button("Update to IELTS Expert \(update.version)") { installer.install() }.disabled(!installer.canInstall)
            if let url = URL(string: update.installer) { Link("Download Manually", destination: url) }
        }
    }
}

private struct UpdateDetails: View {
    @Environment(LibraryModel.self) private var library
    @Environment(UpdateModel.self) private var updates
    @Environment(AppInstaller.self) private var installer
    @Binding var isPresented: Bool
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
                    if let failure = installer.failure {
                        Text(failure).font(.caption).foregroundStyle(.red)
                    }
                    if installer.isReady {
                        Text("The update will install when you quit.").foregroundStyle(.secondary)
                    } else if installer.isBusy {
                        ProgressView("Preparing the app update…").controlSize(.small)
                    } else {
                        Text("Update without leaving the app. Your question pack and records are kept.").font(.caption).foregroundStyle(.secondary)
                        if let url = URL(string: update.installer) { Link("Download Manually", destination: url).font(.caption) }
                    }
                    HStack {
                        if !installer.isReady && !installer.isBusy {
                            Button("Skip This Version") {
                                updates.skip(update)
                                isPresented = updates.packUpdate != nil
                            }
                        }
                        Spacer()
                        Button("Later") { isPresented = false }
                        Button(installer.isReady ? "Restart to Update" : "Update Now") {
                            isPresented = false
                            if installer.isReady { installer.restart() } else { installer.install() }
                        }
                        .disabled(!installer.canInstall)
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
                            if library.isInstalling { ProgressView().controlSize(.small) }
                            Button("Update Pack") { install(update) }.disabled(library.isInstalling || installer.isBusy)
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

    private func install(_ update: PackUpdate) {
        error = nil
        Task {
            do {
                if try await library.install(update.release) { updates.packInstalled() }
                isPresented = false
            } catch { self.error = error.localizedDescription }
        }
    }
}

/// The result of a manual check from the menu.
enum UpdateAlert {
    static func check(_ updates: UpdateModel, installer: AppInstaller) async {
        let alert = NSAlert()
        if installer.isReady {
            alert.messageText = String(localized: "The update will install when you quit.")
            alert.addButton(withTitle: String(localized: "Restart to Update"))
            alert.addButton(withTitle: String(localized: "Later"))
            if alert.runModal() == .alertFirstButtonReturn { installer.restart() }
            return
        }
        switch await updates.check() {
        case .upToDate:
            alert.messageText = String(localized: "You’re Up to Date")
            alert.informativeText = "IELTS Expert \(AppConfiguration.version)"
        case .found:
            alert.messageText = String(localized: "An Update Is Available")
            alert.informativeText = String(localized: "See what’s new at the bottom of the sidebar in the main window.")
            if updates.appUpdate != nil, installer.canInstall, !installer.isReady {
                installer.install()
                return
            }
        case .failed(let message):
            alert.alertStyle = .warning
            alert.messageText = String(localized: "Can’t Check for Updates")
            alert.informativeText = message
        }
        alert.runModal()
    }
}
