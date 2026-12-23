using System.Globalization;
using IELTSExpert.Text;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace IELTSExpert.Experiments;

/// <summary>Measures where WinUI puts lines and the controls between words, for every way of setting the line height.</summary>
public sealed partial class LayoutExperiment : UserControl
{
    private const double Box = 24;

    private readonly TextBlock log = new() { FontFamily = new FontFamily("Consolas"), FontSize = 11, IsTextSelectionEnabled = true };
    private readonly VariableSizedWrapGrid samples = new() { Orientation = Orientation.Horizontal, ItemWidth = 210, ItemHeight = 170, MaximumRowsOrColumns = 7 };
    private readonly List<(string Name, RichTextBlock Text, List<Border> Boxes)> all = [];

    public LayoutExperiment()
    {
        AutomationProperties.SetAutomationId(log, "experiment-log");
        var look = new TextLook(new Exam.Computer.ExamTheme(Core.Settings.ExamContrast.BlackOnWhite, Core.Settings.ExamTextSize.Regular), 16);
        var (line, baseline) = look.Line;
        var below = (Box - line) / 2 + line - baseline;
        foreach (var strategy in Enum.GetValues<LineStackingStrategy>())
        {
            foreach (var height in new[] { 0.0, 24, 30, 36 })
            {
                Add($"{strategy} {height} text", strategy, height, null);
                Add($"{strategy} {height} plain", strategy, height, new Thickness(0));
                Add($"{strategy} {height} lowered", strategy, height, new Thickness(0, 0, 0, -below));
                Add($"{strategy} {height} lowered+3", strategy, height, new Thickness(0, 3, 0, -below));
            }
        }
        log.Text = string.Create(CultureInfo.InvariantCulture, $"line {line:0.00}, baseline {baseline:0.00}, below {below:0.00}");
        Content = new ScrollViewer { Content = new StackPanel { Padding = new Thickness(16), Spacing = 16, Children = { samples, log } } };
        Loaded += (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Measure);
    }

    private void Add(string name, LineStackingStrategy strategy, double height, Thickness? margin)
    {
        var boxes = new List<Border>();
        var paragraph = new Paragraph { FontFamily = Exam.Computer.ExamTheme.Font, FontSize = 16, LineStackingStrategy = strategy, LineHeight = height };
        void Line(string text, bool hasBox)
        {
            if (paragraph.Inlines.Count > 0) paragraph.Inlines.Add(new LineBreak());
            paragraph.Inlines.Add(new Run { Text = text });
            if (!hasBox || margin is not { } space) return;
            var box = new Border { Width = 60, Height = Box, Margin = space, BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Colors.Gray) };
            boxes.Add(box);
            paragraph.Inlines.Add(new InlineUIContainer { Child = box });
        }
        Line("Agp one ", true);
        Line("Agp two", false);
        Line("Agp three ", true);
        Line("Agp four ", true);
        var text = new RichTextBlock { Blocks = { paragraph }, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        all.Add((name, text, boxes));
        samples.Children.Add(new StackPanel { Children = { new TextBlock { Text = name, FontSize = 10, Opacity = 0.6 }, new Border { Child = text, Background = new SolidColorBrush(Colors.LightYellow), HorizontalAlignment = HorizontalAlignment.Left } } });
    }

    private void Measure()
    {
        foreach (var (name, text, boxes) in all)
        {
            var tops = ((Paragraph)text.Blocks[0]).Inlines.OfType<Run>().Select(run => run.ContentStart.GetCharacterRect(LogicalDirection.Forward)).Select(rect => string.Create(CultureInfo.InvariantCulture, $"{rect.Y:0.0}+{rect.Height:0.0}"));
            var places = boxes.Select(box => box.TransformToVisual(text).TransformPoint(new Point()).Y).Select(y => y.ToString("0.0", CultureInfo.InvariantCulture));
            log.Text += string.Create(CultureInfo.InvariantCulture, $"\n{name,-34} height {text.ActualHeight:0.0} baseline {text.BaselineOffset:0.0} lines {string.Join(" ", tops)} boxes {string.Join(" ", places)}");
        }
        log.Text += "\nend";
    }
}
