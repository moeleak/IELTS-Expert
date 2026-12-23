using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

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
