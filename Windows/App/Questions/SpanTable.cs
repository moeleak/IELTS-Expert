using IELTSExpert.Core.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace IELTSExpert.Questions;

/// <summary>A table whose cells can span rows and columns. Grid can't share the width between columns by what they contain.</summary>
/// <param name="columns">The number of columns.</param>
/// <param name="rows">The number of rows.</param>
/// <param name="minimumWidth">Of a column.</param>
/// <param name="line">The width of the border of the cells. Neighbouring cells share it.</param>
internal sealed partial class SpanTable(int columns, int rows, double minimumWidth, double line) : Panel
{
    private readonly List<TableLayout.Placement> places = [];
    private double[] widths = [];
    private double[] heights = [];

    public void Add(UIElement cell, TableLayout.Placement place)
    {
        places.Add(place);
        Children.Add(cell);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var ideal = new double[columns];
        Array.Fill(ideal, minimumWidth);
        foreach (var (cell, place) in Children.Zip(places))
        {
            if (place.ColumnSpan > 1) continue;
            cell.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            ideal[place.Column] = Math.Max(ideal[place.Column], Math.Ceiling(cell.DesiredSize.Width) - line);
        }
        widths = TableLayout.Distribute(ideal, availableSize.Width - line);
        var cells = new List<(TableLayout.Placement, double)>();
        foreach (var (cell, place) in Children.Zip(places))
        {
            cell.Measure(new Size(Span(widths, place.Column, place.ColumnSpan) + line, double.PositiveInfinity));
            cells.Add((place, Math.Ceiling(cell.DesiredSize.Height) - line));
        }
        heights = TableLayout.RowHeights(rows, cells);
        return new Size(widths.Sum() + line, heights.Sum() + line);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (cell, place) in Children.Zip(places))
        {
            cell.Arrange(new Rect(Span(widths, 0, place.Column), Span(heights, 0, place.Row), Span(widths, place.Column, place.ColumnSpan) + line, Span(heights, place.Row, place.RowSpan) + line));
        }
        return finalSize;
    }

    private static double Span(double[] lengths, int start, int count) => lengths.Skip(start).Take(count).Sum();
}
