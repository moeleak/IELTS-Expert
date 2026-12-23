using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace IELTSExpert.Questions;

/// <summary>Two views side by side when there is enough room, otherwise one above the other.</summary>
internal sealed partial class AdaptivePair : Panel
{
    private readonly UIElement first, second;
    private bool isStacked;

    public AdaptivePair(UIElement first, UIElement second)
    {
        this.first = first;
        this.second = second;
        Children.Add(first);
        Children.Add(second);
    }

    /// <summary>The room that both need side by side, including the space between them.</summary>
    public required double MinimumWidth { get; init; }

    /// <summary>The widths of both when they are side by side, by the room without the space between them.</summary>
    public required Func<double, (double First, double Second)> Widths { get; init; }
    public required double ColumnSpacing { get; init; }
    public required double RowSpacing { get; init; }

    /// <summary>When stacked, the second view comes first.</summary>
    public bool IsReversed { get; init; }

    protected override Size MeasureOverride(Size availableSize)
    {
        isStacked = availableSize.Width < MinimumWidth;
        if (isStacked)
        {
            first.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            second.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            return new Size(Math.Max(first.DesiredSize.Width, second.DesiredSize.Width), first.DesiredSize.Height + RowSpacing + second.DesiredSize.Height);
        }
        var (left, right) = Widths(Math.Min(availableSize.Width, 10_000) - ColumnSpacing);
        first.Measure(new Size(left, double.PositiveInfinity));
        second.Measure(new Size(right, double.PositiveInfinity));
        return new Size(left + ColumnSpacing + right, Math.Max(first.DesiredSize.Height, second.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (isStacked)
        {
            var (above, below) = IsReversed ? (second, first) : (first, second);
            above.Arrange(new Rect(0, 0, finalSize.Width, above.DesiredSize.Height));
            below.Arrange(new Rect(0, above.DesiredSize.Height + RowSpacing, finalSize.Width, below.DesiredSize.Height));
            return finalSize;
        }
        var (left, right) = Widths(finalSize.Width - ColumnSpacing);
        first.Arrange(new Rect(0, 0, left, first.DesiredSize.Height));
        second.Arrange(new Rect(left + ColumnSpacing, 0, right, second.DesiredSize.Height));
        return finalSize;
    }
}
