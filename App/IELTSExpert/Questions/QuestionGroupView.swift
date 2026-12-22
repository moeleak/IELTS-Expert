import IELTSPackKit
import SwiftUI

struct QuestionNumber: View {
    @Environment(ExamSession.self) private var session
    let number: Int

    var body: some View {
        Button { session.current = number } label: {
            Text("\(number)")
                .font(.callout.monospacedDigit().bold())
                .frame(minWidth: 20)
                .padding(.vertical, 1)
                .foregroundStyle(session.current == number ? AnyShapeStyle(.white) : AnyShapeStyle(.primary))
                .background(session.current == number ? AnyShapeStyle(.tint) : AnyShapeStyle(.quaternary), in: .rect(cornerRadius: 5))
        }
        .buttonStyle(.plain)
        .accessibilityLabel("第 \(number) 题")
    }
}

struct QuestionPrompt: View {
    let question: Question

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            QuestionNumber(number: question.number)
            Text(question.prompt.attributed).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
        }
    }
}

struct QuestionGroupView: View {
    @Environment(ExamSession.self) private var session
    let group: QuestionGroup

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 4) {
                Text(group.range).font(.title3.bold())
                Text(group.instructions.attributed).foregroundStyle(.secondary).textSelection(.enabled)
            }
            if let image = group.image { PackImage(path: image).frame(maxWidth: 640, maxHeight: 520, alignment: .leading) }
            content
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    @ViewBuilder
    private var content: some View {
        switch group.body {
        case .completion(let blocks, _):
            if let title = group.title ?? group.subtitle { Text(title).font(.headline) }
            BlocksView(blocks: blocks) { BlankField(number: $0).id($0) }
        case .singleChoice(let isJudgement):
            VStack(alignment: .leading, spacing: 20) {
                ForEach(group.questions) { SingleChoiceView(question: $0, isJudgement: isJudgement).id($0.number) }
            }
        case .multiChoice(let stem, let options):
            MultiChoiceView(group: group, stem: stem, options: options).id(group.questions[0].number)
        case .matching(let matching):
            // 宽度足够时题目与选项并排，拖动距离更短。
            ViewThatFits(in: .horizontal) {
                HStack(alignment: .top, spacing: 24) {
                    slots(matching).frame(minWidth: 320, maxWidth: .infinity, alignment: .leading)
                    OptionBank(group: group, matching: matching).frame(width: 260)
                }
                VStack(alignment: .leading, spacing: 16) {
                    OptionBank(group: group, matching: matching)
                    slots(matching)
                }
            }
        case .labelling(_, let options):
            LabellingView(group: group, options: options)
        }
    }

    private func slots(_ matching: QuestionGroup.Matching) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            if let title = group.title { Text(title).font(.headline) }
            BlocksView(blocks: matching.content) { OptionSlot(number: $0, group: group, matching: matching).id($0) }
        }
    }
}

/// 包内图片，点击放大。
struct PackImage: View {
    @Environment(LibraryModel.self) private var library
    @State private var image: NSImage?
    @State private var error: String?
    @State private var isZoomed = false
    let path: String

    var body: some View {
        Group {
            if let image {
                Button { isZoomed = true } label: {
                    Image(nsImage: image).resizable().scaledToFit()
                        .frame(maxWidth: image.size.width, maxHeight: image.size.height)
                        .background(.white)
                        .clipShape(.rect(cornerRadius: 8))
                }
                .buttonStyle(.plain)
                .help("点击放大")
                .accessibilityLabel("题目图片")
            } else if let error {
                ContentUnavailableView("图片无法显示", systemImage: "photo", description: Text(error))
            } else {
                ProgressView().frame(maxWidth: .infinity, minHeight: 160)
            }
        }
        .task(id: path) {
            do {
                guard let data = try await library.content?.reader.data(at: path) else { return }
                image = NSImage(data: data)
                if image == nil { error = "图片格式无法识别" }
            } catch { self.error = error.localizedDescription }
        }
        .sheet(isPresented: $isZoomed) {
            if let image { ZoomedImage(image: image) }
        }
    }
}

private struct ZoomedImage: View {
    @Environment(\.dismiss) private var dismiss
    @State private var scale = 1.0
    let image: NSImage

    var body: some View {
        ScrollView([.horizontal, .vertical]) {
            Image(nsImage: image).resizable().scaledToFit()
                .frame(width: image.size.width * scale, height: image.size.height * scale)
                .background(.white)
        }
        .frame(minWidth: 700, idealWidth: 960, minHeight: 500, idealHeight: 700)
        .toolbar {
            ToolbarItem { Slider(value: $scale, in: 0.5...3) { Text("缩放") }.frame(width: 160) }
            ToolbarItem(placement: .confirmationAction) { Button("完成") { dismiss() } }
        }
    }
}
