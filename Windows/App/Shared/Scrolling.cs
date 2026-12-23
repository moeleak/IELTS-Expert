using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace IELTSExpert.Shared;

internal static class Scrolling
{
    /// <summary>A page that scrolls up and down.</summary>
    /// <param name="name">Containers without a name are missing for assistive apps.</param>
    /// <param name="isText">There may be nothing in it that the Tab key can reach, so the page itself takes the keys that scroll.</param>
    public static ScrollViewer Page(UIElement content, string id, string name, bool isText = false)
    {
        var viewer = new ScrollViewer { Content = Middle(content), HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsTabStop = isText };
        AutomationProperties.SetAutomationId(viewer, id);
        AutomationProperties.SetName(viewer, name);
        return viewer;
    }

    /// <summary>Keeps a column with a largest width in the middle of a page. A ScrollViewer moves its own content twice as far to the right as it should.</summary>
    public static Grid Middle(UIElement column) => new() { Children = { column } };

    /// <summary>Scrolls until there is room for a small window below a line of text. At its end, the page becomes longer for that, and stays so.</summary>
    /// <param name="line">In the coordinates of <paramref name="text"/>.</param>
    /// <param name="height">From the bottom of the line to the bottom of the app.</param>
    public static async Task MakeRoomBelowAsync(FrameworkElement text, Rect line, double height)
    {
        var missing = Math.Ceiling(text.TransformToVisual(null).TransformBounds(line).Bottom + height - text.XamlRoot.Size.Height);
        var parent = VisualTreeHelper.GetParent(text);
        while (parent is not (null or ScrollViewer)) parent = VisualTreeHelper.GetParent(parent);
        if (missing <= 0 || parent is not ScrollViewer { Content: FrameworkElement content } viewer) return;
        var shortage = viewer.VerticalOffset + missing + viewer.ViewportHeight - content.DesiredSize.Height;
        if (shortage > 0)
        {
            var margin = content.Margin;
            content.Margin = new Thickness(margin.Left, margin.Top, margin.Right, margin.Bottom + shortage);
            viewer.UpdateLayout();
        }
        var scrolled = new TaskCompletionSource();
        void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args) { if (!args.IsIntermediate) scrolled.TrySetResult(); }
        viewer.ViewChanged += OnViewChanged;
        // The event could be missing when something else scrolls at the same time.
        if (viewer.ChangeView(null, viewer.VerticalOffset + missing, null, disableAnimation: true)) await Task.WhenAny(scrolled.Task, Task.Delay(300));
        viewer.ViewChanged -= OnViewChanged;
    }

    /// <summary>Where new pages will be scrolled to.</summary>
    private static readonly ConditionalWeakTable<ScrollViewer, object> Pending = [];

    /// <summary>How far a page is scrolled, from 0 to 1. Unlike the distance, it keeps its meaning when the text becomes larger.</summary>
    public static double Position(this ScrollViewer viewer) => Pending.TryGetValue(viewer, out var position) ? (double)position : viewer.ScrollableHeight > 0 ? viewer.VerticalOffset / viewer.ScrollableHeight : 0;

    /// <summary>Scrolls a new page to where the old one was, as soon as it has its content.</summary>
    public static void Restore(this ScrollViewer viewer, double position)
    {
        if (position <= 0) return;
        Pending.AddOrUpdate(viewer, position);
        void OnLayoutUpdated(object? sender, object args)
        {
            if (viewer.ScrollableHeight <= 0 || viewer.ActualHeight <= 0) return;
            viewer.LayoutUpdated -= OnLayoutUpdated;
            viewer.ViewChanged += OnViewChanged;
            // Without a change, there is no event.
            if (!viewer.ChangeView(null, position * viewer.ScrollableHeight, null, disableAnimation: true)) OnViewChanged(null, null);
        }
        void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs? args)
        {
            viewer.ViewChanged -= OnViewChanged;
            Pending.Remove(viewer);
        }
        viewer.LayoutUpdated += OnLayoutUpdated;
        // Another page can replace this one before it was ever shown.
        viewer.Unloaded += (_, _) => { if (!viewer.IsLoaded) viewer.LayoutUpdated -= OnLayoutUpdated; };
    }
}
