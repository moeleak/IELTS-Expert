using System.Diagnostics;
using System.Globalization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Text;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Questions;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.TestPages;

/// <summary>Annotatable text with blanks and gaps, long enough to notice slow layout and scrolling. The UI tests open it with <c>-Page Text -Style 1</c>; release builds don't contain it.</summary>
public sealed partial class TextPage : UserControl, IAnnotationActions
{
    private const int Copies = 100;
    private static readonly string[] Options = ["a printing press", "two reading rooms", "the old town hall", "a garden behind the building"];

    private readonly TextBlock status = Status("page-status"), log = Status("page-log"), trace = Status("page-trace");
    private readonly ContentControl body = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, IsTabStop = false };
    private readonly Dictionary<string, List<AnnotationMark>> marks = [];
    private readonly Dictionary<string, AnnotatedText> texts = [];
    private readonly Dictionary<int, string> answers = [];
    private ScrollViewer? viewer;
    private ExamTheme? theme;
    private long nextId;

    public TextPage(int style)
    {
        var styles = new ComboBox { ItemsSource = new[] { "Exam, black on white", "Exam, yellow on black", "Native" } };
        AutomationProperties.SetAutomationId(styles, "page-style");
        styles.SelectionChanged += (_, _) => Build(styles.SelectedIndex);
        var scroll = new Button { Content = "Scroll through the text" };
        AutomationProperties.SetAutomationId(scroll, "page-scroll");
        scroll.Click += async (_, _) => await MeasureScrollingAsync();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { styles, scroll, status, trace } };
        var grid = new Grid { Padding = new Thickness(16), RowSpacing = 8, RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() } };
        Grid.SetRow(log, 1);
        Grid.SetRow(body, 2);
        grid.Children.Add(bar);
        grid.Children.Add(log);
        grid.Children.Add(body);
        Content = grid;
        styles.SelectedIndex = style;
    }

    private static TextBlock Status(string id)
    {
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, IsTextSelectionEnabled = false, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(text, id);
        return text;
    }

    private void Build(int style)
    {
        var watch = Stopwatch.StartNew();
        theme = style switch { 0 => new ExamTheme(ExamContrast.BlackOnWhite, ExamTextSize.Regular), 1 => new ExamTheme(ExamContrast.YellowOnBlack, ExamTextSize.Large), _ => null };
        texts.Clear();
        marks.Clear();
        answers.Clear();
        var look = new TextLook(theme, theme?.Points ?? 14);
        var drag = new OptionDrag();
        var column = new StackPanel { Spacing = 14, Padding = new Thickness(16) };
        for (var copy = 0; copy < Copies; copy++)
        {
            var first = copy * 2 + 1;
            TextContent content = new(
            [
                new Inline.Text("The library opened in "), new Inline.Blank(first), new Inline.Text(" and lent more than 2,000 books in its first year. Visitors could borrow them for up to three weeks, "),
                new Inline.Text("but not", InlineStyle.Bold), new Inline.Text(" on Sundays."), new Inline.LineBreak(),
                new Inline.Text("Later it bought "), new Inline.Blank(first + 1), new Inline.Text(", which "), new Inline.Text("nobody", InlineStyle.Italic),
                new Inline.Text(" had expected, and its "), new Inline.Text("reading club", InlineStyle.Underline), new Inline.Text(" met there every other Tuesday evening until late in the winter."),
            ]);
            var anchor = $"text-{copy}";
            var text = new AnnotatedText(content, look, anchor, number => number % 2 == 1 ? Blank(number, look) : Gap(number, look, drag)) { Annotations = this, Identifier = anchor };
            texts[anchor] = text;
            if (copy == 0) Trace(text);
            column.Children.Add(text);
        }
        viewer = new ScrollViewer { Content = column, IsTabStop = false };
        AutomationProperties.SetAutomationId(viewer, "page-scroller");
        AutomationProperties.SetName(viewer, "Text");
        var bank = new StackPanel { Spacing = 9, Padding = new Thickness(16), Width = 240 };
        foreach (var option in Options) bank.Children.Add(Chip(option, look, drag));
        var clicks = 0;
        var clickable = new AnnotatedText(new TextContent("This text can be clicked like an option, and a part of it can be selected."), look, "option") { Annotations = this, Identifier = "page-option" };
        clickable.IsOption = true;
        clickable.Clicked = () => log.Text = $"clicked {++clicks}";
        texts["option"] = clickable;
        bank.Children.Add(clickable);
        var grid = new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { viewer, bank } };
        if (theme is not null)
        {
            grid.Background = theme[color => color.Background];
            grid.RequestedTheme = theme.ElementTheme;
        }
        Grid.SetColumn(bank, 1);
        body.Content = grid;

        // Two frames later the text is on the screen.
        var frames = 0;
        void Finish(object? sender, object args)
        {
            if (++frames < 2) return;
            CompositionTarget.Rendering -= Finish;
            status.Text = string.Create(CultureInfo.InvariantCulture, $"{Copies} texts appeared after {watch.ElapsedMilliseconds} ms");
        }
        CompositionTarget.Rendering += Finish;
    }

    /// <summary>Records which events reach the text.</summary>
    private void Trace(UIElement text)
    {
        trace.Text = "";
        void Add(string name, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) => trace.Text += $"{name} {args.OriginalSource?.GetType().Name ?? "null"}{(args.Handled ? " handled" : "")}; ";
        text.AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) => Add("pressed", args)), true);
        text.AddHandler(PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) => Add("released", args)), true);
        text.AddHandler(PointerCaptureLostEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) => Add("lost", args)), true);
    }

    private FrameworkElement Blank(int number, TextLook look)
    {
        if (look.Theme is not null)
        {
            var blank = new ExamBlank(number, look);
            blank.Input.GotFocus += (_, _) => { blank.IsCurrent = true; log.Text = $"focus {number}"; };
            blank.Input.LostFocus += (_, _) => blank.IsCurrent = false;
            blank.Input.Submitted += () => log.Text = $"submitted {number}: {blank.Input.Text}";
            return blank;
        }
        var field = new TextBox { Width = 150, PlaceholderText = $"{number}", TextAlignment = TextAlignment.Center, IsSpellCheckEnabled = false };
        look.PutInLine(field, 32);
        field.GotFocus += (_, _) => log.Text = $"focus {number}";
        AutomationProperties.SetAutomationId(field, $"blank-{number}");
        AutomationProperties.SetName(field, $"Question {number}");
        return field;
    }

    private FrameworkElement Gap(int number, TextLook look, OptionDrag drag)
    {
        var label = new TextBlock { FontFamily = look.Font, FontSize = look.Size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var frame = new Microsoft.UI.Xaml.Shapes.Rectangle { RadiusX = 5, RadiusY = 5, StrokeThickness = 1 };
        if (theme is not null) label.Foreground = theme[color => color.Text];
        var gap = new Grid { Children = { frame, label }, MinWidth = 130, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        var place = new ContentControl { Content = gap, IsTabStop = false, VerticalContentAlignment = VerticalAlignment.Stretch };
        look.PutInLine(place, Math.Round(26 * look.Size / 16));
        AutomationProperties.SetAutomationId(place, $"slot-{number}");
        AutomationProperties.SetName(place, $"Question {number}");
        void Update(bool isTargeted)
        {
            var answer = answers.GetValueOrDefault(number);
            label.Text = answer ?? $"{number}";
            label.FontWeight = answer is null ? FontWeights.Bold : FontWeights.Normal;
            label.Margin = new Thickness(8, 0, 8, 0);
            frame.StrokeDashArray = answer is null ? [4, 2.5] : null;
            frame.StrokeThickness = isTargeted ? 2 : 1;
            frame.Stroke = theme is null ? label.Foreground : theme[color => isTargeted ? color.Accent : color.Navigation];
            AutomationProperties.SetHelpText(place, answer ?? "");
        }
        Update(false);
        updates[number] = () => Update(false);
        drag.AddSource(place, () => answers.TryGetValue(number, out var answer) ? new OptionPayload("group", answer, number) : null, () => Preview(answers[number], look), () => log.Text = $"tapped {number}");
        drag.AddTarget(place, _ => true, payload =>
        {
            if (payload.Source is { } source) { answers.Remove(source); updates[source](); }
            answers[number] = payload.Label;
            updates[number]();
            log.Text = $"dropped {payload.Label} on {number}";
        }, Update);
        return place;
    }

    private readonly Dictionary<int, Action> updates = [];

    private ContentControl Chip(string option, TextLook look, OptionDrag drag)
    {
        var chip = new ContentControl { Content = Preview(option, look), IsTabStop = false, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(chip, $"chip-{Array.IndexOf(Options, option)}");
        AutomationProperties.SetName(chip, option);
        drag.AddSource(chip, () => new OptionPayload("group", option), () => Preview(option, look), () => log.Text = $"picked {option}");
        return chip;
    }

    private Border Preview(string option, TextLook look)
    {
        var label = new TextBlock { Text = option, FontFamily = look.Font, FontSize = look.Size, TextWrapping = TextWrapping.Wrap };
        var chip = new Border { Child = label, Padding = new Thickness(7, 3, 7, 3), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Gray), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        if (theme is null) return chip;
        label.Foreground = theme[color => color.Text];
        chip.Background = theme[color => color.Background];
        return chip;
    }

    /// <summary>Scrolls to the end in two seconds and reports how long the frames took.</summary>
    private async Task MeasureScrollingAsync()
    {
        if (viewer is null) return;
        var watch = Stopwatch.StartNew();
        var times = new List<double>();
        var finished = new TaskCompletionSource();
        void Step(object? sender, object args)
        {
            times.Add(watch.Elapsed.TotalMilliseconds);
            var progress = Math.Min(1, watch.Elapsed.TotalSeconds / 2);
            viewer.ChangeView(null, viewer.ScrollableHeight * progress, null, disableAnimation: true);
            if (progress >= 1) finished.TrySetResult();
        }
        CompositionTarget.Rendering += Step;
        await finished.Task;
        CompositionTarget.Rendering -= Step;
        var intervals = times.Zip(times.Skip(1), (before, after) => after - before).Order().ToList();
        log.Text = string.Create(CultureInfo.InvariantCulture, $"scrolled: {intervals.Count} frames, half within {intervals[intervals.Count / 2]:0} ms, 95% within {intervals[intervals.Count * 95 / 100]:0} ms, slowest {intervals[^1]:0} ms");
    }

    // MARK: Annotations

    public void Add(string anchor, TextSpan range, TextContent content, string? note)
    {
        var list = marks.TryGetValue(anchor, out var known) ? known : marks[anchor] = [];
        list.Add(new AnnotationMark(++nextId, range, note));
        log.Text = $"{(note is null ? "highlight" : "note")} {range.Start}+{range.Length} “{content.Quote(range)}” {note}";
        texts[anchor].Show([.. list]);
    }

    public void Update(long id, string? note) => Change(id, mark => mark with { Note = note });

    public void Delete(long id) => Change(id, _ => null);

    public void Open(long id) => log.Text = $"opened {id}";

    private void Change(long id, Func<AnnotationMark, AnnotationMark?> change)
    {
        foreach (var (anchor, list) in marks)
        {
            var index = list.FindIndex(mark => mark.Id == id);
            if (index < 0) continue;
            if (change(list[index]) is { } changed) list[index] = changed;
            else list.RemoveAt(index);
            log.Text = $"{list.Count} marks in {anchor}";
            texts[anchor].Show([.. list]);
        }
    }
}
