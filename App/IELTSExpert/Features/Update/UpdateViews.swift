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
                    Label(updates.appUpdate == nil ? "题库有新版本" : "有新版本", systemImage: "arrow.down.circle.fill")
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
                        Text("下载全部题库")
                        Spacer()
                        Button("暂停", systemImage: "pause.fill") { library.pauseFullDownload() }
                            .labelStyle(.iconOnly).buttonStyle(.borderless)
                    }
                } currentValueLabel: {
                    Text("\(progress.received.formattedSize) / \(progress.total.formattedSize)").monospacedDigit()
                }
                .font(.caption)
            case .paused(let message):
                HStack {
                    Text(message ?? "下载已暂停").font(.caption).foregroundStyle(message == nil ? Color.secondary : .red)
                    Spacer()
                    Button("继续") { library.startFullDownload() }.controlSize(.small)
                }
            }
        }
        .padding(12)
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
                    Text("将在浏览器中下载安装包。下载后把新版本拖入“应用程序”替换即可，做题记录会保留。").font(.caption).foregroundStyle(.secondary)
                    HStack {
                        Button("跳过此版本") {
                            updates.skip(update)
                            isPresented = updates.packUpdate != nil
                        }
                        Spacer()
                        Button("稍后") { isPresented = false }
                        Button("下载") {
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
                    Text("题库 \(update.release.version)").font(.headline)
                    if update.requiresAppUpdate {
                        Text("新题库需要 App \(update.release.minimumAppVersion) 或更高版本，请先更新 App。").foregroundStyle(.secondary)
                    } else {
                        Text("只会下载有变化的内容，更新完成前仍可使用现有题库。").font(.caption).foregroundStyle(.secondary)
                        if let error { Text(error).foregroundStyle(.red) }
                        HStack {
                            Spacer()
                            if isInstalling { ProgressView().controlSize(.small) }
                            Button("更新题库") { install(update) }.disabled(isInstalling)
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
        switch await updates.checkManually(installedPack: installedPack) {
        case .upToDate:
            alert.messageText = "已是最新版本"
            alert.informativeText = "IELTS Expert \(AppConfiguration.version)"
        case .found:
            alert.messageText = "有可用的更新"
            alert.informativeText = "请在主窗口侧边栏底部查看更新内容。"
        case .failed(let message):
            alert.alertStyle = .warning
            alert.messageText = "检查更新失败"
            alert.informativeText = message
        }
        alert.runModal()
    }
}
