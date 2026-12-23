using IELTSExpert.Core.Settings;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Settings;

/// <summary>A small picture of an appearance of the exam. Lines stand for the text.</summary>
internal static class AppearancePreview
{
    private static readonly double[] Passage = [70, 80, 74, 80, 52];

    public static FrameworkElement Create(ExamAppearance appearance, ExamContrast contrast, bool isChosen)
    {
        var picture = new Border { Child = appearance == ExamAppearance.Computer ? Computer(new ExamTheme(contrast, ExamTextSize.Regular)) : Native(), Style = Styles.Find("PreviewStyle") };
        var frame = new Border { Child = picture, Style = Styles.Find(isChosen ? "ChosenPreviewStyle" : "OtherPreviewStyle") };
        AutomationProperties.SetAccessibilityView(frame, AccessibilityView.Raw);
        return frame;
    }

    private static Grid Computer(ExamTheme theme)
    {
        Border Block(double width, double height, Func<ExamTheme.Palette, uint> color) => new() { Width = width, Height = height, Background = theme[color], HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        StackPanel Lines(double[] widths)
        {
            var lines = new StackPanel { Spacing = 5, Opacity = 0.55 };
            foreach (var width in widths) lines.Children.Add(Block(width, 3, color => color.Text));
            return lines;
        }

        var menu = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        for (var line = 0; line < 3; line++) menu.Children.Add(Block(9, 1.5, color => color.Text));
        var header = new Grid { Padding = new Thickness(8, 0, 8, 0), BorderBrush = theme[color => color.Hairline], BorderThickness = new Thickness(0, 0, 0, 1), Children = { Block(30, 7, color => color.Brand), menu } };

        var banner = new Border { Margin = new Thickness(6), Height = 12, Background = theme[color => color.Banner], BorderBrush = theme[color => color.BannerBorder], BorderThickness = new Thickness(1) };
        var selected = Block(double.NaN, 10, color => color.Selected);
        selected.HorizontalAlignment = HorizontalAlignment.Stretch;
        var number = new Border { Width = 12, Height = 9, BorderBrush = theme[color => color.Accent], BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left };
        var questions = new StackPanel { Spacing = 5, Children = { number, selected, Lines([58, 50]) } };
        var passage = Lines(Passage);
        var divider = new Border { Width = 1.5, Background = theme[color => color.Control] };
        var panes = new Grid { ColumnSpacing = 8, Padding = new Thickness(8, 0, 8, 0), ColumnDefinitions = { new(), new() { Width = GridLength.Auto }, new() }, Children = { passage, divider, questions } };
        Grid.SetColumn(divider, 1);
        Grid.SetColumn(questions, 2);

        var numbers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (var index = 0; index < 9; index++)
        {
            var isAnswered = index < 3;
            var mark = Block(12, 2, color => isAnswered ? color.Answered : color.Track);
            mark.VerticalAlignment = VerticalAlignment.Top;
            numbers.Children.Add(mark);
        }
        var submit = Block(20, 14, color => color.Submit);
        submit.HorizontalAlignment = HorizontalAlignment.Right;
        var footer = new Grid { Children = { numbers, submit } };

        return Rows(theme[color => color.Background], (18, header), (24, banner), (null, panes), (14, footer));
    }

    private static Grid Native()
    {
        static Border Block(double width, double height, string style, double radius) => new() { Width = width, Height = height, CornerRadius = new CornerRadius(radius), Style = Styles.Find(style), VerticalAlignment = VerticalAlignment.Center };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, Children = { Block(20, 9, "PreviewControlStyle", 2), Block(26, 9, "AccentLineStyle", 2) } };
        var header = new Grid { Padding = new Thickness(8, 0, 8, 0), Children = { buttons } };

        var passage = new StackPanel { Spacing = 5 };
        foreach (var width in Passage)
        {
            var line = Block(width, 3, "PreviewTextStyle", 1.5);
            line.HorizontalAlignment = HorizontalAlignment.Left;
            passage.Children.Add(line);
        }
        var options = new StackPanel { Spacing = 6 };
        for (var index = 0; index < 3; index++) options.Children.Add(Block(double.NaN, 14, index == 0 ? "PreviewChosenStyle" : "PreviewControlStyle", 3));
        var panes = new Grid { ColumnSpacing = 8, Padding = new Thickness(8), ColumnDefinitions = { new(), new() }, Children = { passage, options } };
        Grid.SetColumn(options, 1);

        var numbers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        for (var index = 0; index < 9; index++) numbers.Children.Add(Block(9, 8, index < 3 ? "PreviewChosenStyle" : "PreviewControlStyle", 2));

        return Rows(null, (20, header), (null, panes), (20, numbers));
    }

    /// <param name="rows">From top to bottom. The one without a height takes the remaining space.</param>
    private static Grid Rows(Brush? background, params ReadOnlySpan<(double? Height, FrameworkElement View)> rows)
    {
        var grid = new Grid { Background = background };
        foreach (var (height, view) in rows)
        {
            grid.RowDefinitions.Add(height is { } fixedHeight ? new RowDefinition { Height = new GridLength(fixedHeight) } : new RowDefinition());
            Grid.SetRow(view, grid.Children.Count);
            grid.Children.Add(view);
        }
        return grid;
    }
}
