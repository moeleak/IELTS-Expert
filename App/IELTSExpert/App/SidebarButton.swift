import SwiftUI

/// Puts the button that shows and hides the sidebar beside the window buttons, where it stays while the sidebar moves.
///
/// The button that SwiftUI adds to the toolbar moves to the other half of the toolbar while the sidebar opens.
/// That lays out the whole toolbar in the middle of the animation, which then stops for several frames.
struct SidebarButton: NSViewRepresentable {
    @Binding var columns: NavigationSplitViewVisibility

    func makeNSView(context: Context) -> SidebarButtonAnchor { SidebarButtonAnchor() }

    func updateNSView(_ view: SidebarButtonAnchor, context: Context) {
        let isOpen = columns != .detailOnly
        view.update(title: isOpen ? String(localized: "Hide Sidebar") : String(localized: "Show Sidebar")) {
            withAnimation { columns = isOpen ? .detailOnly : .all }
        }
    }
}

/// An empty view that adds the button to its window and removes it again when the view goes away.
final class SidebarButtonAnchor: NSView {
    private let button = TitlebarButton()
    private let accessory = NSTitlebarAccessoryViewController()
    private var action: () -> Void = {}
    private weak var toolbar: NSToolbar?

    init() {
        super.init(frame: .zero)
        button.image = NSImage(systemSymbolName: "sidebar.leading", accessibilityDescription: nil)
        button.imagePosition = .imageOnly
        button.symbolConfiguration = NSImage.SymbolConfiguration(textStyle: .body, scale: .large)
        button.target = self
        button.action = #selector(toggle)
        button.setAccessibilityIdentifier("toggle-sidebar")
        // No glass: the title bar cuts off its shadow, and the system's button has none above a sidebar either.
        button.bezelStyle = .accessoryBar
        button.showsBorderOnlyWhileMouseInside = true
        button.controlSize = .large
        button.contentTintColor = .labelColor
        button.translatesAutoresizingMaskIntoConstraints = false
        let container = NSView()
        container.addSubview(button)
        NSLayoutConstraint.activate([
            button.widthAnchor.constraint(equalToConstant: 36),
            button.leadingAnchor.constraint(equalTo: container.leadingAnchor, constant: 8),
            button.trailingAnchor.constraint(equalTo: container.trailingAnchor),
            button.centerYAnchor.constraint(equalTo: container.centerYAnchor),
        ])
        container.setFrameSize(NSSize(width: 44, height: button.fittingSize.height))
        accessory.view = container
        accessory.layoutAttribute = .leading
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    func update(title: String, action: @escaping () -> Void) {
        button.toolTip = title
        button.setAccessibilityLabel(title)
        self.action = action
    }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        NotificationCenter.default.removeObserver(self)
        accessory.removeFromParent()
        toolbar = nil
        guard let window else { return }
        NotificationCenter.default.addObserver(self, selector: #selector(followToolbar), name: NSWindow.didUpdateNotification, object: window)
        followToolbar()
    }

    /// A toolbar covers the buttons that were in the title bar before it and takes their clicks, so the button always comes after the toolbar.
    @objc private func followToolbar() {
        guard let window, let current = window.toolbar, current !== toolbar else { return }
        toolbar = current
        accessory.removeFromParent()
        window.addTitlebarAccessoryViewController(accessory)
    }

    @objc private func toggle() { action() }
}

/// Works with the first click in an inactive window, as the buttons in the toolbar do.
private final class TitlebarButton: NSButton {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}
