using IELTSExpert.Core.Model;
using IELTSExpert.Core.Text;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Questions;

/// <summary>The content of a question: texts, tables and boxes with blanks or gaps.</summary>
internal static class Blocks
{
    private const double IndentWidth = 20;

    /// <param name="anchor">The beginning of the names under which annotations are stored.</param>
    /// <param name="blank">Creates the control for a blank.</param>
    public static StackPanel Create(QuestionContext context, IReadOnlyList<Block> blocks, string anchor, Func<int, TextLook, FrameworkElement> blank, bool isBold = false)
    {
        var column = new StackPanel { Spacing = context.Theme is null ? 8 : 12 };
        foreach (var (index, block) in blocks.Index())
        {
            var place = $"{anchor}/{index}";
            column.Children.Add(block switch
            {
                Block.Text text => Text(context, text.Content, place, blank, isBold),
                Block.Table table => Table(context, table.Content, place, blank),
                Block.Box box => Box(context, Create(context, box.Content, place, blank, isBold)),
                _ => throw new ArgumentOutOfRangeException(nameof(blocks)),
            });
        }
        return column;
    }

    private static FrameworkElement Text(QuestionContext context, BlockText content, string anchor, Func<int, TextLook, FrameworkElement> blank, bool isBold)
    {
        var text = context.Text(new TextContent(content.Inlines), anchor, isBold ? TextRole.Bold : TextRole.Body, content.Centered, blank);
        FrameworkElement view = text;
        if (content.Bullet is { } bullet)
        {
            var look = context.Look();
            var label = new TextBlock { Text = bullet, FontFamily = look.Font, FontSize = look.Size, Height = look.Line.Height };
            if (context.Theme is { } theme) label.Foreground = theme[color => color.Text];
            else label.Style = Styles.Find("SecondaryTextStyle");
            view = text.WithLeading(label, 6);
        }
        view.Margin = new Thickness(content.Indent * IndentWidth, 0, 0, 0);
        return view;
    }

    private static Border Box(QuestionContext context, StackPanel content)
    {
        var box = new Border { Child = content, Padding = new Thickness(12) };
        if (context.Theme is { } theme)
        {
            box.BorderBrush = theme[color => color.Text];
            box.BorderThickness = new Thickness(1);
        }
        else
        {
            box.Style = Styles.Find("BoxStyle");
        }
        return box;
    }

    private static SpanTable Table(QuestionContext context, BlockTable content, string anchor, Func<int, TextLook, FrameworkElement> blank)
    {
        var (places, columns) = TableLayout.Place(content.Rows);
        var line = content.Bordered ? 1 : 0;
        var table = new SpanTable(columns, content.Rows.Count, minimumWidth: 44, line) { HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (row, cells) in content.Rows.Index())
        {
            foreach (var (column, cell) in cells.Index())
            {
                var frame = Cell(context, Create(context, cell.Blocks, $"{anchor}/{row}.{column}", blank, isBold: cell.IsHeader && context.Theme is not null), new Thickness(line), cell.IsHeader);
                frame.Padding = new Thickness(8);
                table.Add(frame, places[row][column]);
            }
        }
        return table;
    }

    public static Border Cell(QuestionContext context, UIElement content, Thickness line, bool isHeader = false)
    {
        var frame = new Border { Child = content };
        if (context.Theme is { } theme) frame.BorderBrush = theme[color => color.Text];
        else frame.Style = Styles.Find(isHeader ? "HeaderCellStyle" : "CellStyle");
        frame.BorderThickness = line;
        return frame;
    }
}
