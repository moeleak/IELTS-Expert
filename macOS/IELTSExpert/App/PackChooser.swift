import IELTSCore
import SwiftUI

/// The first screen of the standard edition: where should the questions come from?
struct PackChooser: View {
    @Environment(LibraryModel.self) private var library

    var body: some View {
        VStack(spacing: 32) {
            VStack(spacing: 10) {
                Image(systemName: "shippingbox").font(.system(size: 48, weight: .light)).foregroundStyle(.tint)
                Text("Choose a Question Pack").font(.largeTitle.bold())
                Text("You can change this later in Settings.").foregroundStyle(.secondary)
            }
            HStack(spacing: 16) {
                if library.hasOnlinePack {
                    PackCard(title: "Online Pack", symbol: "icloud.and.arrow.down", detail: "Each exercise is downloaded when you open it. You can also download everything at once.") {
                        Task { await library.openOnlinePack() }
                    }
                    .accessibilityIdentifier("pack-online")
                }
                PackCard(title: "File on This Mac", symbol: "folder", detail: "Choose an .ieltspack file, or drag it into this window.") { library.isChoosingPack = true }
                    .accessibilityIdentifier("pack-file")
            }
            .fixedSize(horizontal: false, vertical: true)
            UpdateLink()
        }
        .padding(40)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

private struct PackCard: View {
    @State private var isHovering = false
    let title: LocalizedStringKey
    let symbol: String
    let detail: LocalizedStringKey
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            VStack(spacing: 12) {
                Image(systemName: symbol).font(.system(size: 30)).foregroundStyle(.tint).frame(height: 38)
                Text(title).font(.title3.weight(.semibold))
                Text(detail).font(.callout).foregroundStyle(.secondary).multilineTextAlignment(.center)
                Spacer(minLength: 0)
            }
            .padding(20)
            .frame(width: 260)
            .frame(maxHeight: .infinity)
            .background(.quaternary.opacity(isHovering ? 0.8 : 0.4), in: .rect(cornerRadius: 14))
            .overlay { RoundedRectangle(cornerRadius: 14).strokeBorder(isHovering ? AnyShapeStyle(.tint) : AnyShapeStyle(.separator)) }
            .contentShape(.rect(cornerRadius: 14))
        }
        .buttonStyle(.plain)
        .onHover { isHovering = $0 }
    }
}
