using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

internal static class Scrolling
{
    /// <summary>A page that scrolls up and down.</summary>
    /// <param name="name">Containers without a name are missing for assistive apps.</param>
    public static ScrollViewer Page(UIElement content, string id, string name)
    {
        var viewer = new ScrollViewer { Content = content, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsTabStop = false };
        AutomationProperties.SetAutomationId(viewer, id);
        AutomationProperties.SetName(viewer, name);
        return viewer;
    }

    /// <summary>How far a page is scrolled, from 0 to 1. Unlike the distance, it keeps its meaning when the text becomes larger.</summary>
    public static double Position(this ScrollViewer viewer) => viewer.ScrollableHeight > 0 ? viewer.VerticalOffset / viewer.ScrollableHeight : 0;

    /// <summary>Scrolls a new page to where the old one was, as soon as it has its content.</summary>
    public static void Restore(this ScrollViewer viewer, double position)
    {
        if (position <= 0) return;
        void OnLayoutUpdated(object? sender, object args)
        {
            if (viewer.ScrollableHeight <= 0 || viewer.ActualHeight <= 0) return;
            viewer.LayoutUpdated -= OnLayoutUpdated;
            viewer.ChangeView(null, position * viewer.ScrollableHeight, null, disableAnimation: true);
        }
        viewer.LayoutUpdated += OnLayoutUpdated;
    }
}
