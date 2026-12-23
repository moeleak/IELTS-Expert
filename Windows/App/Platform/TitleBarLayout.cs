using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace IELTSExpert.Platform;

/// <summary>Keeps the controls of a title bar beside the buttons of the window, and makes them react there.</summary>
/// <remarks>
/// WinUI leaves room for the buttons of the window in pixels of the screen instead of its own units, so at 200% there is twice as much room as necessary (microsoft-ui-xaml #10344).
/// It also doesn't notice when a control appears or moves while the title bar keeps its size. A click on the control would then move the window.
/// </remarks>
internal sealed class TitleBarLayout
{
    private readonly Window window;
    private readonly TitleBar bar;
    private (Rect Content, Rect RightHeader, double Scale) places;

    private TitleBarLayout(Window window, TitleBar bar) => (this.window, this.bar) = (window, bar);

    public static void Follow(Window window, TitleBar bar)
    {
        var layout = new TitleBarLayout(window, bar);
        bar.LayoutUpdated += (_, _) => layout.Update();
        // The buttons of the window also change without a new layout, for example in full screen.
        window.AppWindow.Changed += (_, args) => { if (args.DidSizeChange || args.DidPresenterChange) layout.Update(); };
    }

    private void Update()
    {
        if (!bar.IsLoaded || VisualTreeHelper.GetChildrenCount(bar) == 0 || VisualTreeHelper.GetChild(bar, 0) is not Grid { ColumnDefinitions: [.., var last] }) return;
        var scale = bar.XamlRoot.RasterizationScale;
        var room = window.AppWindow.TitleBar.RightInset / scale;
        if (last.Width.Value != room)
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
