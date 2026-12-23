using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Text;

/// <summary>The calculations of a table whose cells can span rows and columns.</summary>
public static class TableLayout
{
    public readonly record struct Placement(int Row, int Column, int RowSpan = 1, int ColumnSpan = 1);

    /// <summary>Fills the next free cell, following the same rules as HTML.</summary>
    public static (IReadOnlyList<IReadOnlyList<Placement>> Cells, int Columns) Place(IReadOnlyList<IReadOnlyList<TableCell>> rows)
    {
        var occupied = new HashSet<(int Row, int Column)>();
        var columns = 0;
        var cells = new List<IReadOnlyList<Placement>>();
        for (var row = 0; row < rows.Count; row++)
        {
            var column = 0;
            var placed = new List<Placement>();
            foreach (var cell in rows[row])
            {
                while (occupied.Contains((row, column))) column++;
                var rowSpan = Math.Min(cell.RowSpan, rows.Count - row);
                for (var r = row; r < row + rowSpan; r++)
                {
                    for (var c = column; c < column + cell.ColumnSpan; c++) occupied.Add((r, c));
                }
                placed.Add(new Placement(row, column, rowSpan, cell.ColumnSpan));
                column += cell.ColumnSpan;
                columns = Math.Max(columns, column);
            }
            cells.Add(placed);
        }
        return (cells, columns);
    }

    /// <summary>Narrow columns keep their ideal width; the others share what is left.</summary>
    public static double[] Distribute(IReadOnlyList<double> ideal, double available)
    {
        double[] widths = [.. ideal];
        if (ideal.Sum() <= available) return widths;
        var open = Enumerable.Range(0, widths.Length).ToList();
        var space = available;
        while (open.Count > 0)
        {
            var share = space / open.Count;
            var fitting = open.Where(column => ideal[column] <= share).ToList();
            if (fitting.Count == 0)
            {
                foreach (var column in open) widths[column] = Math.Max(0, share);
                break;
            }
            foreach (var column in fitting)
            {
                space -= ideal[column];
                open.Remove(column);
            }
        }
        return widths;
    }

    /// <summary>The height of every row. A cell that spans several rows makes the last of them higher when it needs more room.</summary>
    /// <param name="cells">The cells with the height that each needs.</param>
    public static double[] RowHeights(int rows, IReadOnlyCollection<(Placement Place, double Height)> cells)
    {
        var heights = new double[rows];
        foreach (var isSpanning in new[] { false, true })
        {
            foreach (var (place, height) in cells.Where(cell => cell.Place.RowSpan > 1 == isSpanning))
            {
                var missing = height - heights[place.Row..(place.Row + place.RowSpan)].Sum();
                if (missing > 0) heights[place.Row + place.RowSpan - 1] += missing;
            }
        }
        return heights;
    }
}
