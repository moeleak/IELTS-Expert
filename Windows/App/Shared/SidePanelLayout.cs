using CommunityToolkit.WinUI.Controls;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

/// <summary>A screen with a panel at the right that can be resized. All exercises share its width.</summary>
internal sealed partial class SidePanelLayout : Grid, IDisposable
{
    private const double SmallestPanel = 240, LargestPanel = 480;

    private readonly AppSettings settings;
    private readonly double mainWidth;
    private readonly ColumnDefinition panelColumn = new() { Width = GridLength.Auto };
    private readonly GridSplitter splitter;
    private FrameworkElement? panel;

    /// <param name="mainWidth">The screen beside the panel needs this much.</param>
    public SidePanelLayout(AppSettings settings, FrameworkElement main, double mainWidth)
    {
        this.settings = settings;
        this.mainWidth = mainWidth;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(panelColumn);
        Children.Add(main);
        splitter = Splitter();
        SizeChanged += (_, _) => Limit();
    }

    /// <summary>Null hides the panel.</summary>
    public FrameworkElement? Panel
    {
        get => panel;
        set
        {
            if (panel is not null)
            {
                Remember();
                Children.Remove(panel);
                Children.Remove(splitter);
            }
            panel = value;
            if (value is null)
            {
                (panelColumn.MinWidth, panelColumn.MaxWidth) = (0, double.PositiveInfinity);
                panelColumn.Width = GridLength.Auto;
                return;
            }
            SetColumn(splitter, 1);
            SetColumn(value, 2);
            Children.Add(splitter);
            Children.Add(value);
            panelColumn.Width = new GridLength(settings.SidePanelWidth);
            Limit();
        }
    }

    public void Dispose()
    {
        if (panel is not null) Remember();
    }

    /// <summary>The handle between two columns.</summary>
    public static GridSplitter Splitter()
    {
        var splitter = new GridSplitter { Width = 10, ResizeDirection = GridSplitter.GridResizeDirection.Columns, AllowFocusOnInteraction = false };
        AutomationProperties.SetName(splitter, L.T("Resize"));
        return splitter;
    }

    private void Remember()
    {
        // It has no width before it was shown.
        if (panelColumn.ActualWidth > 0) settings.SidePanelWidth = panelColumn.ActualWidth;
    }

    private void Limit()
    {
        if (panel is null || ActualWidth == 0) return;
        panelColumn.MinWidth = SmallestPanel;
        panelColumn.MaxWidth = Math.Max(SmallestPanel, Math.Min(LargestPanel, ActualWidth - mainWidth - splitter.Width));
    }
}
