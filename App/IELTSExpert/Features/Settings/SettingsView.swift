import AppKit
import SwiftUI

struct SettingsView: View {
    var body: some View {
        TabView {
            Tab("通用", systemImage: "gearshape") { GeneralSettings() }
            Tab("题库", systemImage: "shippingbox") { PackSettings() }
        }
        .frame(width: 480)
        .scenePadding()
    }
}

private struct GeneralSettings: View {
    @Environment(UpdateModel.self) private var updates
    @AppStorage("TextSize") private var textSize = 14.0

    var body: some View {
        @Bindable var updates = updates
        Form {
            LabeledContent("题目文字大小") {
                HStack {
                    Slider(value: $textSize, in: TextSizeMenu.range, step: 1) { Text("题目文字大小") }.labelsHidden()
                    Text("\(Int(textSize))").monospacedDigit().frame(width: 24, alignment: .trailing)
                }
            }
            Toggle("自动检查更新", isOn: $updates.checksAutomatically)
            Text("启动时和每 24 小时检查一次。做题时不会提示，也不会自动安装。").font(.caption).foregroundStyle(.secondary)
            LabeledContent("版本", value: "\(AppConfiguration.version)（\(AppConfiguration.isOfflineEdition ? "离线版" : "在线版")）")
            LabeledContent("做题记录") { Button("在访达中显示") { NSWorkspace.shared.activateFileViewerSelecting([AppConfiguration.supportDirectory]) } }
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
                LabeledContent("题库", value: manifest.title)
                LabeledContent("版本", value: manifest.contentVersion)
                LabeledContent("内容", value: "听力 \(manifest.counts.listening)、阅读 \(manifest.counts.reading)、写作 \(manifest.counts.writing)、拼写 \(manifest.counts.spelling)、机经 \(manifest.counts.recall)")
            } else {
                Text("题库尚未打开。")
            }
            if let pack = library.customPack {
                LabeledContent("当前文件", value: pack.lastPathComponent)
                Button("改用默认题库") { Task { await library.useDefaultPack() } }.disabled(navigator.activity != nil)
            } else if library.online != nil {
                online
            }
        }
        .formStyle(.grouped)
        .confirmationDialog("清除已下载的题库？", isPresented: $isConfirmingClear) {
            Button("清除", role: .destructive) { Task { await library.clearDownloads() } }
        } message: {
            Text("做题记录、笔记和作文不受影响。之后做题需要重新下载。")
        }
    }

    @ViewBuilder
    private var online: some View {
        LabeledContent("已下载", value: library.isStreaming ? library.downloadedBytes.formattedSize : "全部内容，可离线使用")
        if library.isStreaming {
            switch library.fullDownload {
            case .running(let progress):
                LabeledContent("下载全部") {
                    HStack {
                        ProgressView(value: progress.fraction)
                        Button("暂停") { library.pauseFullDownload() }
                    }
                }
            case .idle: Button("下载全部内容（还需 \(library.missingBytes.formattedSize)）") { library.startFullDownload() }
            case .paused(let message):
                if let message { Text(message).foregroundStyle(.red) }
                Button("继续下载（还需 \(library.missingBytes.formattedSize)）") { library.startFullDownload() }
            }
        }
        Button("清除已下载内容…", role: .destructive) { isConfirmingClear = true }.disabled(navigator.activity != nil)
    }
}
