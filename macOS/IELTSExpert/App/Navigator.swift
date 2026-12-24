import IELTSCore
import SwiftUI

/// Remembers what fills the window: a section of the sidebar, or an activity.
@Observable
final class Navigator {
    var section: SidebarSection? = .listening
    /// Kept here, because the main view is created again after each exercise.
    var columns = NavigationSplitViewVisibility.all
    private(set) var activity: Activity?
    /// Counts the changes of the activity.
    @ObservationIgnored private(set) var visit = 0
    /// The exercise on the screen. It has to be saved when the app ends.
    @ObservationIgnored weak var exercise: (any Exercise)?

    func open(_ activity: Activity) { show(activity) }
    func close() { show(nil) }

    private func show(_ activity: Activity?) {
        visit += 1
        self.activity = activity
    }
}
