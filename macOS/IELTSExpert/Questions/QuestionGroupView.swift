import IELTSCore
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
        .accessibilityLabel("Question \(number)")
    }
}

struct QuestionPrompt: View {
    @Environment(\.examTheme) private var theme
    let question: Question

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: theme == nil ? 8 : 4) {
            if theme == nil { QuestionNumber(number: question.number) } else { ExamNumber(number: question.number) }
            AnnotatedText(question.prompt, anchor: "\(question.id)/prompt").fixedSize(horizontal: false, vertical: true)
        }
    }
}

struct QuestionGroupView: View {
    @Environment(ExamSession.self) private var session
    @Environment(\.examTheme) private var theme
    let group: QuestionGroup
    let focusedBlank: FocusState<Int?>.Binding

    var body: some View {
        VStack(alignment: .leading, spacing: theme == nil ? 14 : 20) {
            VStack(alignment: .leading, spacing: theme == nil ? 4 : 9) {
                Text(group.range).font(theme?.font(weight: .bold) ?? .title3.bold())
                AnnotatedText(group.instructions, anchor: "\(group.id)/instructions", style: TextStyle(isSecondary: true))
            }
            if theme != nil, case .labelling(let image?, let options) = group.body {
                // The exam puts the map on the left and the answers on the right; stack them when there is no room.
                ViewThatFits(in: .horizontal) {
                    HStack(alignment: .top, spacing: 32) {
                        PackImage(path: image).frame(width: 560, alignment: .topLeading)
                        ExamMatrix(group: group, options: options).frame(minWidth: 480, idealWidth: 480, maxWidth: .infinity, alignment: .topLeading)
                    }
                    VStack(alignment: .leading, spacing: 20) {
                        PackImage(path: image).frame(maxWidth: 640, alignment: .leading)
                        ExamMatrix(group: group, options: options)
                    }
                }
            } else {
                if let image { PackImage(path: image).frame(maxWidth: 640, maxHeight: 520, alignment: .leading) }
                content
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var image: String? {
        switch group.body {
        case .completion(_, let image), .labelling(let image, _): image
        case .matching(let matching): matching.image
        case .singleChoice, .multiChoice: nil
        }
    }

    @ViewBuilder
    private var content: some View {
        switch group.body {
        case .completion(let blocks, _):
            if let title = group.title ?? group.subtitle { AnnotatedText(title, anchor: "\(group.id)/title", style: .title) }
            BlocksView(blocks: blocks, anchor: "\(group.id)/content") { BlankField(number: $0, focus: focusedBlank).id($0) }
        case .singleChoice(let isJudgement):
            VStack(alignment: .leading, spacing: theme == nil ? 20 : 26) {
                ForEach(group.questions) { SingleChoiceView(question: $0, isJudgement: isJudgement, showsLetters: session.showsOptionLetters(group)).id($0.number) }
            }
        case .multiChoice(let stem, let options):
            MultiChoiceView(group: group, stem: stem, options: options).id(group.questions[0].number)
        case .matching(let matching):
            if theme != nil {
                computerMatching(matching)
            } else {
                nativeMatching(matching)
            }
        case .labelling(_, let options):
            if theme == nil { LabellingView(group: group, options: options) } else { ExamMatrix(group: group, options: options) }
        }
    }

    /// With enough width, questions and options sit side by side to shorten the drag.
    private func nativeMatching(_ matching: MatchingContent) -> some View {
        ViewThatFits(in: .horizontal) {
            HStack(alignment: .top, spacing: 24) {
                slots(matching).frame(minWidth: 320, idealWidth: 320, maxWidth: .infinity, alignment: .leading)
                OptionBank(group: group, matching: matching).frame(width: 260)
            }
            VStack(alignment: .leading, spacing: 16) {
                OptionBank(group: group, matching: matching)
                slots(matching)
            }
        }
    }

    @ViewBuilder
    private func computerMatching(_ matching: MatchingContent) -> some View {
        let bank = ExamOptionBank(group: group, matching: matching)
        if session.isInPassage(group) {
            // The gaps are above the paragraphs in the passage on the left.
            bank
        } else {
            ViewThatFits(in: .horizontal) {
                HStack(alignment: .top, spacing: 40) {
                    slots(matching).frame(minWidth: 380, idealWidth: 560, maxWidth: 720, alignment: .leading)
                    bank.frame(minWidth: 200, idealWidth: 320, maxWidth: 420, alignment: .leading)
                    Spacer(minLength: 0)
                }
                VStack(alignment: .leading, spacing: 24) {
                    slots(matching)
                    bank
                }
            }
        }
    }

    private func slots(_ matching: MatchingContent) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            if let title = group.title { AnnotatedText(title, anchor: "\(group.id)/title", style: .title) }
            BlocksView(blocks: matching.content, anchor: "\(group.id)/content") { OptionSlot(number: $0, group: group, matching: matching).id($0) }
        }
    }
}

/// An image from the pack.
struct PackImage: View {
    @Environment(\.examTheme) private var theme
    @Environment(\.packContent) private var content
    @State private var image: NSImage?
    @State private var error: String?
    @State private var isZoomed = false
    let path: String
    /// Whether a click enlarges it.
    var isZoomable = true

    var body: some View {
        Group {
            if let image {
                if isZoomable {
                    Button { isZoomed = true } label: { picture(image) }
                        .buttonStyle(.plain)
                        .help("Click to enlarge")
                        .accessibilityLabel("Question image")
                } else {
                    picture(image).accessibilityLabel("Question image")
                }
            } else if let error {
                ContentUnavailableView("Can’t Show Image", systemImage: "photo", description: Text(error))
            } else {
                ProgressView().frame(maxWidth: .infinity, minHeight: 160)
            }
        }
        .task(id: path) {
            do {
                guard let data = try await content?.data(at: path) else { return }
                image = NSImage(data: data)
                if image == nil { error = String(localized: "The image format isn’t recognised") }
            } catch { self.error = error.localizedDescription }
        }
        .sheet(isPresented: $isZoomed) {
            if let image { ZoomedImage(image: image) }
        }
    }

    private func picture(_ image: NSImage) -> some View {
        Image(nsImage: image).resizable().scaledToFit()
            .frame(maxWidth: image.size.width, maxHeight: image.size.height)
            .background(.white)
            .clipShape(.rect(cornerRadius: theme == nil ? 8 : 0))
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
            ToolbarItem { Slider(value: $scale, in: 0.5...3) { Text("Zoom") }.frame(width: 160) }
            ToolbarItem(placement: .confirmationAction) { Button("Done") { dismiss() } }
        }
    }
}
