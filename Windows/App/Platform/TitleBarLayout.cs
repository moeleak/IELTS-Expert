using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace IELTSExpert.Platform;

/// <summary>Shows the icon of a title bar, keeps its controls beside the buttons of the window, and makes them react there.</summary>
/// <remarks>
/// With an icon of its own, the title bar of WinUI turns the pointer into the arrow after every layout anywhere in the window, until the mouse moves again (microsoft-ui-xaml #11942).
/// It leaves room for the buttons of the window in pixels of the screen instead of its own units, so at 200% there is twice as much room as necessary (#10344).
/// It also doesn't notice when a control appears or moves while the title bar keeps its size. A click on the control would then move the window.
/// </remarks>
internal sealed class TitleBarLayout
{
    /// <summary>The columns of the title bar in WinUI.</summary>
    private const int IconColumn = 5, ColumnCount = 12;

    private readonly Window window;
    private readonly TitleBar bar;
    private readonly FrameworkElement icon;
    private (Rect Content, Rect RightHeader, double Scale) places;

    private TitleBarLayout(Window window, TitleBar bar, FrameworkElement icon) => (this.window, this.bar, this.icon) = (window, bar, icon);

    /// <param name="icon">Has 16 units on each side.</param>
    public static void Follow(Window window, TitleBar bar, FrameworkElement icon)
    {
        icon.Margin = new Thickness(0, 0, 16, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        window.Activated += (_, args) => icon.Opacity = args.WindowActivationState == WindowActivationState.Deactivated ? 0.5 : 1;
        var layout = new TitleBarLayout(window, bar, icon);
        bar.LayoutUpdated += (_, _) => layout.Update();
        // The buttons of the window also change without a new layout, for example in full screen.
        window.AppWindow.Changed += (_, args) => { if (args.DidSizeChange || args.DidPresenterChange) layout.Update(); };
    }

    private void Update()
    {
        if (!bar.IsLoaded || VisualTreeHelper.GetChildrenCount(bar) == 0 || VisualTreeHelper.GetChild(bar, 0) is not Grid { ColumnDefinitions: { Count: ColumnCount } columns } grid) return;
        if (icon.Parent is null)
        {
            Grid.SetColumn(icon, IconColumn);
            grid.Children.Add(icon);
        }
        var scale = bar.XamlRoot.RasterizationScale;
        var inset = window.AppWindow.TitleBar.RightInset;
        // Without a meaning while the window is minimized.
        if (inset < 0) return;
        // WinUI rounds the width to a float.
        var (last, room) = (columns[^1], inset / scale);
        if (Math.Abs(last.Width.Value - room) > 0.01)
        {
            // This leads to another layout, and then to the places.
            last.Width = new GridLength(room);
            return;
        }
        var current = (Place(bar.Content), Place(bar.RightHeader), scale);
        if (current == places) return;
        places = current;
        // Any change of a property makes the title bar look at its controls again. There is no back button, so this one has no other effect.
        bar.IsBackButtonEnabled = !bar.IsBackButtonEnabled;
    }

    private static Rect Place(object? control) => control is FrameworkElement { Visibility: Visibility.Visible } element
        ? element.TransformToVisual(null).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight))
        : default;
}
