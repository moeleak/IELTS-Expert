import IELTSPackKit
import SwiftData
import SwiftUI

extension FocusedValues {
    /// The current window uses the exam style; the View menu then changes the matching text size.
    @Entry var isComputerExam: Bool?
}

/// Whether the notes panel is open, and which note is being edited.
@Observable
final class ExamNotes {
    var isPresented = false
    /// The note to write next. Its row takes the focus as soon as it appears, and clears this.
    /// Not its identifier, which SwiftData replaces when a new note is saved.
    var requested: Annotation?

    func open(_ annotation: Annotation) {
        requested = annotation
        isPresented = true
    }
}

/// The frame of the exam style: header, bottom navigation, arrows, submission page, options and notes panel.
struct ComputerShell<Status: View, Accessory: View, Content: View, Navigation: View>: View {
    @AppStorage(ExamTextSize.key) private var textSize = ExamTextSize.regular
    @AppStorage(ExamContrast.key) private var contrast = ExamContrast.blackOnWhite
    @State private var notes = ExamNotes()
    @State private var showsOptions = false
    @State private var showsMessages = false

    /// Whether the submission page is showing.
    @Binding var isSubmitting: Bool
    let notesPanel: NotesPanel
    /// The progress shown on the submission page.
    let summary: String
    let previous: (() -> Void)?
    let next: (() -> Void)?
    let onExit: () -> Void
    let onSubmit: () -> Void
    @ViewBuilder let status: Status
    @ViewBuilder let accessory: Accessory
    @ViewBuilder let content: Content
    @ViewBuilder let navigation: Navigation

    private var theme: ExamTheme { ExamTheme(contrast: contrast, size: textSize) }

    var body: some View {
        HStack(spacing: 0) {
            VStack(spacing: 0) {
                header
                ZStack(alignment: .bottomTrailing) {
                    Group {
                        if isSubmitting { SubmissionPage(summary: summary, onSubmit: onSubmit) } else { content }
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                    arrows
                }
                footer
            }
            if notes.isPresented { notesPanel }
        }
        .overlay(alignment: .topTrailing) { if showsMessages { messages } }
        .overlay { if showsOptions { ExamOptions(isPresented: $showsOptions, textSize: $textSize, contrast: $contrast, onSubmissionPage: { isSubmitting = true }, onExit: onExit) } }
        .font(theme.font())
        .foregroundStyle(theme[\.text])
        .tint(theme[\.mark])
        .background(theme[\.background])
        .environment(\.examTheme, theme)
        .environment(\.colorScheme, theme.colorScheme)
        .environment(notes)
        .focusedSceneValue(\.isComputerExam, true)
    }

    // MARK: Header

    private var header: some View {
        HStack(spacing: 0) {
            Text("IELTS Expert").font(.system(size: 21, weight: .heavy)).foregroundStyle(theme[\.brand]).fixedSize()
            VStack(alignment: .leading, spacing: 3) {
                Text("Test taker ID").font(.custom("Arial", fixedSize: 16).bold())
                status.font(.custom("Arial", fixedSize: 13))
            }
            .fixedSize()
            .padding(.leading, 30)
            Spacer(minLength: 16)
            accessory
            Spacer(minLength: 8)
            Image(systemName: "wifi").font(.system(size: 18, weight: .semibold)).frame(width: 54, height: 56).accessibilityLabel("Connected")
            HeaderButton(title: "Messages", symbol: "bell") { showsMessages.toggle() }
            HeaderButton(title: "Options", symbol: "line.3.horizontal") { showsOptions = true }
                .accessibilityIdentifier("exam-options")
            if !isSubmitting {
                HeaderButton(title: notes.isPresented ? "Hide notes" : "Show notes", symbol: "square.and.pencil") { notes.isPresented.toggle() }
                    .accessibilityIdentifier("exam-notes")
            }
        }
        .padding(.leading, 16)
        .padding(.trailing, 10)
        .frame(height: 56)
        .overlay(alignment: .bottom) { theme[\.hairline].frame(height: 1) }
    }

    /// Below the bell. A click anywhere closes it.
    private var messages: some View {
        ZStack(alignment: .topTrailing) {
            Color.clear.contentShape(.rect).onTapGesture { showsMessages = false }
            Text("You have no messages.")
                .font(.custom("Arial", fixedSize: 14))
                .padding(16)
                .background(theme[\.background], in: .rect(cornerRadius: 4))
                .overlay { RoundedRectangle(cornerRadius: 4).strokeBorder(theme[\.popoverFrame]) }
                .shadow(color: theme[\.text].opacity(0.25), radius: 5, y: 2)
                .padding(.top, 60)
                .padding(.trailing, 16 + (notes.isPresented ? NotesPanel.width : 0))
        }
    }

    // MARK: Footer

    private var footer: some View {
        HStack(spacing: 0) {
            navigation.frame(maxWidth: .infinity)
            Button { isSubmitting.toggle() } label: {
                Image(systemName: "checkmark")
                    .font(.system(size: 17, weight: .heavy))
                    .foregroundStyle(isSubmitting ? theme[\.buttonText] : theme[\.control])
                    .frame(width: 77, height: 54)
                    .background(isSubmitting ? theme[\.button] : theme[\.submit])
                    .contentShape(.rect)
            }
            .buttonStyle(.plain)
            .help("Review your answers")
            .accessibilityLabel("Review your answers")
            .accessibilityIdentifier("submit")
        }
        .frame(height: 54)
        .background(theme[\.background])
    }

    private var arrows: some View {
        HStack(spacing: 2) {
            ArrowButton(title: "Previous", symbol: "arrow.left", fill: theme[\.previousButton], action: isSubmitting ? { isSubmitting = false } : previous)
            ArrowButton(title: "Next", symbol: "arrow.right", fill: theme[\.button], action: isSubmitting ? nil : next)
        }
        .padding(.trailing, 32)
        .padding(.bottom, 34)
    }
}

private struct HeaderButton: View {
    @Environment(\.examTheme) private var theme
    @State private var isHovering = false
    let title: String
    let symbol: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 20, weight: .medium))
                .frame(width: 54, height: 56)
                .background(isHovering ? theme?[\.submit] ?? .clear : .clear)
                .contentShape(.rect)
        }
        .buttonStyle(.plain)
        .onHover { isHovering = $0 }
        .help(title)
        .accessibilityLabel(title)
    }
}

private struct ArrowButton: View {
    @Environment(\.examTheme) private var theme
    let title: String
    let symbol: String
    let fill: Color
    let action: (() -> Void)?

    var body: some View {
        if let theme {
            Button { action?() } label: {
                Image(systemName: symbol)
                    .font(.system(size: 24, weight: .black))
                    .foregroundStyle(theme[\.buttonText])
                    .frame(width: 56, height: 56)
                    .background(action == nil ? theme[\.disabledButton] : fill, in: .rect(cornerRadius: 3))
            }
            .buttonStyle(.plain)
            .disabled(action == nil)
            .help(title)
            .accessibilityLabel(title)
        }
    }
}

/// The grey box with the instructions of a part.
struct ExamBanner: View {
    @Environment(\.examTheme) private var theme
    let part: Int
    let text: AttributedString

    var body: some View {
        if let theme {
            VStack(alignment: .leading, spacing: 6) {
                Text("Part \(part)").font(theme.font(weight: .bold))
                Text(text)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 12)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(theme[\.banner], in: .rect(cornerRadius: 4))
            .overlay { RoundedRectangle(cornerRadius: 4).strokeBorder(theme[\.bannerBorder]) }
        }
    }
}

/// Two panes with a square handle that can be dragged.
struct ExamSplit<Leading: View, Trailing: View>: View {
    @Environment(\.examTheme) private var theme
    @State private var fraction = 0.5
    @ViewBuilder let leading: Leading
    @ViewBuilder let trailing: Trailing

    var body: some View {
        if let theme {
            GeometryReader { geometry in
                let width = geometry.size.width
                HStack(spacing: 0) {
                    leading.frame(width: max(0, width * fraction - 1))
                    theme[\.control]
                        .frame(width: 2)
                        .overlay { handle(theme: theme, width: width) }
                        .zIndex(1)
                    trailing.frame(maxWidth: .infinity)
                }
                .coordinateSpace(.named("split"))
            }
        }
    }

    private func handle(theme: ExamTheme, width: CGFloat) -> some View {
        Image(systemName: "arrow.left.and.right")
            .font(.system(size: 13, weight: .bold))
            .foregroundStyle(theme[\.control])
            .frame(width: 36, height: 36)
            .background(theme[\.background])
            .border(theme[\.control], width: 2)
            .contentShape(.rect)
            .gesture(DragGesture(minimumDistance: 1, coordinateSpace: .named("split")).onChanged { fraction = min(max(0.28, $0.location.x / max(width, 1)), 0.72) })
            .pointerStyle(.columnResize)
            .accessibilityLabel("Resize")
    }
}

/// The time in the header. It flashes when 10 and 5 minutes remain.
struct ExamTimeLabel: View {
    let remaining: TimeInterval?
    let elapsed: TimeInterval

    var body: some View {
        let isAlerting = ExamClock.isAlerting(remaining: remaining)
        Text(ExamClock.text(remaining: remaining, elapsed: elapsed))
            .fontWeight(isAlerting ? .bold : .regular)
            .opacity(isAlerting && Int(elapsed) % 2 == 0 ? 0.25 : 1)
            .help(max(0, remaining ?? elapsed).clock)
    }
}

private struct SubmissionPage: View {
    @Environment(\.examTheme) private var theme
    let summary: String
    let onSubmit: () -> Void

    var body: some View {
        if let theme {
            VStack(spacing: 0) {
                HStack(spacing: 24) {
                    VStack(alignment: .leading, spacing: 8) {
                        Text("Click next to continue")
                        Text(summary).foregroundStyle(theme[\.faint])
                    }
                    Spacer()
                    Button(action: onSubmit) {
                        Label("Next", systemImage: "paperplane")
                            .foregroundStyle(theme[\.buttonText])
                            .padding(.horizontal, 26)
                            .frame(height: 42)
                            .background(theme[\.button], in: .rect(cornerRadius: 3))
                            .contentShape(.rect)
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("confirm-submit")
                }
                .frame(maxWidth: 800)
                .padding(.horizontal, 32)
                .padding(.vertical, 40)
                theme[\.hairline].frame(height: 1)
            }
        }
    }
}
