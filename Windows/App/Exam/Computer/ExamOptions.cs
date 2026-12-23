using IELTSExpert.Core.Settings;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace IELTSExpert.Exam.Computer;

internal enum OptionsPage
{
    Options,
    Contrast,
    TextSize,
}

/// <summary>The full-page options opened from the top-right menu: submission page, contrast, text size and exit.</summary>
internal sealed partial class ExamOptions : UserControl
{
    private const double RowHeight = 74;

    private readonly ExamTheme theme;
    private readonly AppSettings settings;
    private readonly OptionsPage page;
    private readonly Actions actions;
    /// <summary>The row with the check mark.</summary>
    private Button? chosen;

    public sealed record Actions(Action<OptionsPage> Show, Action Close, Action OpenSubmissionPage, Action Exit);

    public ExamOptions(ExamTheme theme, AppSettings settings, OptionsPage page, Actions actions)
    {
        this.theme = theme;
        this.settings = settings;
        this.page = page;
        this.actions = actions;
        AutomationProperties.SetAutomationId(this, "options-page");
        AutomationProperties.SetName(this, Title);
        // The focus has to be here, so that the keyboard doesn't reach the questions below.
        IsTabStop = true;
        TabFocusNavigation = KeyboardNavigationMode.Cycle;
        var column = new StackPanel { Spacing = 24, MaxWidth = 748, Padding = new Thickness(24, 0, 24, 24) };
        foreach (var part in page switch { OptionsPage.Contrast => Contrasts(), OptionsPage.TextSize => TextSizes(), _ => Menu() }) column.Children.Add(part);
        var scroller = new ScrollViewer { Content = Scrolling.Middle(column), IsTabStop = false };
        Grid.SetRow(scroller, 1);
        Content = new Grid { RowDefinitions = { new() { Height = new GridLength(100) }, new() }, Background = theme[color => color.Background], Children = { Header(), scroller } };
        // After a choice, the page is created again in the new colours or size.
        Loaded += (_, _) => (chosen ?? (Control)this).Focus(FocusState.Programmatic);
    }

    private string Title => page switch { OptionsPage.Contrast => "Contrast", OptionsPage.TextSize => "Text size", _ => "Options" };

    protected override void OnKeyDown(KeyRoutedEventArgs args)
    {
        base.OnKeyDown(args);
        if (args.Key != VirtualKey.Escape) return;
        args.Handled = true;
        actions.Close();
    }

    private Grid Header()
    {
        var title = theme.FixedLabel(Title, 26);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var cross = theme.Icon("\uE711", 20);
        var close = ExamTheme.Button(cross, "Close options", actions.Close, "close-options");
        (close.Width, close.Height) = (44, 44);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        var header = new Grid { Height = 76, Padding = new Thickness(20, 0, 20, 0), VerticalAlignment = VerticalAlignment.Top, Children = { title, close } };
        if (page == OptionsPage.Options) return header;
        var back = ExamTheme.Button(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { theme.Icon("\uE76B", 18), theme.FixedLabel("Options", 24) } }, "Options", () => actions.Show(OptionsPage.Options), "options-back");
        back.HorizontalAlignment = HorizontalAlignment.Left;
        back.Padding = ExamTheme.TextButtonPadding;
        header.Children.Add(back);
        return header;
    }

    // MARK: Pages

    private IEnumerable<FrameworkElement> Menu()
    {
        var text = theme.Contrast == ExamContrast.BlackOnWhite ? new Func<ExamTheme.Palette, uint>(_ => 0xFFFFFF) : color => color.ButtonText;
        var row = Row(theme.Icon("\uE724", 18, text), theme.FixedLabel("Go to submission page", 17, color: text), theme.Icon("\uE76C", 16, text));
        row.Background = theme[color => color.Brand];
        row.CornerRadius = new CornerRadius(5);
        yield return Wide(ExamTheme.Button(row, "Go to submission page", actions.OpenSubmissionPage, "option-submission"));
        yield return Card(
            OptionRow("Contrast", "\uE7A1", () => actions.Show(OptionsPage.Contrast), theme.Icon("\uE76C", 16), "option-contrast"),
            OptionRow("Text size", "\uE8A3", () => actions.Show(OptionsPage.TextSize), theme.Icon("\uE76C", 16), "option-text-size"));
        // The real exam doesn't have this row, but a practice must be possible to leave at any time.
        yield return Card(OptionRow("Save and exit", "\uF3B1", actions.Exit, theme.Icon("\uE76C", 16), "close-activity"));
    }

    private IEnumerable<FrameworkElement> Contrasts()
    {
        yield return Card([.. Enum.GetValues<ExamContrast>().Select(option => ChoiceRow(option.Label, settings.ExamContrast == option, () => settings.ExamContrast = option, Swatch(option), $"contrast-{option}"))]);
    }

    private IEnumerable<FrameworkElement> TextSizes()
    {
        yield return Card([.. Enum.GetValues<ExamTextSize>().Select(option => ChoiceRow(option.Label, settings.ExamTextSize == option, () => settings.ExamTextSize = option, null, $"text-size-{option}"))]);
    }

    // MARK: Parts

    private Border Card(params Button[] rows)
    {
        var column = new StackPanel();
        foreach (var (index, row) in rows.Index())
        {
            if (index > 0) column.Children.Add(new Border { Height = 1, Background = theme[color => color.BannerBorder] });
            column.Children.Add(row);
        }
        return new Border { Child = column, BorderBrush = theme[color => color.Card], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5) };
    }

    private Button ChoiceRow(string title, bool isChosen, Action clicked, FrameworkElement? trailing, string id)
    {
        var row = OptionRow(title, isChosen ? "\uE73E" : null, clicked, trailing, id);
        if (!isChosen) return row;
        AutomationProperties.SetItemStatus(row, "Selected");
        return chosen = row;
    }

    private Button OptionRow(string title, string? glyph, Action clicked, FrameworkElement? trailing, string id)
    {
        var row = Row(glyph is null ? new Grid() : theme.Icon(glyph, 18), theme.FixedLabel(title, 17), trailing);
        theme.Hover(row, color => color.Hover, brush => row.Background = brush);
        return Wide(ExamTheme.Button(row, title, clicked, id));
    }

    private static Button Wide(Button button)
    {
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        return button;
    }

    private static Grid Row(FrameworkElement icon, FrameworkElement title, FrameworkElement? trailing)
    {
        var row = new Grid { Height = RowHeight, ColumnSpacing = 22, Padding = new Thickness(32, 0, 36, 0), ColumnDefinitions = { new() { Width = new GridLength(24) }, new(), new() { Width = GridLength.Auto } }, Children = { icon, title } };
        Grid.SetColumn(title, 1);
        if (trailing is null) return row;
        Grid.SetColumn(trailing, 2);
        trailing.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(trailing);
        return row;
    }

    /// <summary>A few lines of text in the colours of a contrast.</summary>
    private static Border Swatch(ExamContrast option)
    {
        var sample = new ExamTheme(option, ExamTextSize.Regular);
        var lines = new StackPanel { Spacing = 4 };
        for (var line = 0; line < 4; line++) lines.Children.Add(new Border { Width = line == 0 ? 18 : 44, Height = 2, Background = sample[color => color.Text], HorizontalAlignment = HorizontalAlignment.Left });
        return new Border { Child = lines, Padding = new Thickness(7), Background = sample[color => color.Background], BorderBrush = sample[color => color.BannerBorder], BorderThickness = new Thickness(1) };
    }
}
