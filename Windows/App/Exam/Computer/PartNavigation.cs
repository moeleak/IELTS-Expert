using IELTSExpert.Core;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace IELTSExpert.Exam.Computer;

/// <summary>Bottom navigation: the current part lists its question numbers, the others only show progress.</summary>
internal sealed partial class PartNavigation : UserControl
{
    /// <summary>With large text or a narrow window, use a smaller font instead of cutting off the numbers.</summary>
    private static readonly double[] Ratios = [1, 0.85, 0.72, 0.6];

    private readonly ExamTheme theme;
    private readonly ExamSession session;
    private readonly List<(QuestionMarker Marker, ExamCell Cell)> cells = [];

    /// <summary>The other parts with the number of their questions.</summary>
    private readonly List<(int Index, int Count, TextBlock Progress)> others = [];
    private readonly List<TextBlock> labels = [];
    private readonly Grid row = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private ArrowRow? arrows;
    private double fitted;

    /// <param name="show">Opens a part.</param>
    /// <param name="isSubmitting">On the submission page there is no current part.</param>
    public PartNavigation(ExamTheme theme, ExamSession session, bool isSubmitting, Action<int> show)
    {
        this.theme = theme;
        this.session = session;
        IsTabStop = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        foreach (var (index, unit) in session.Units.Index())
        {
            var isActive = index == session.UnitIndex && !isSubmitting;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = isActive ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            FrameworkElement part = isActive ? Active(unit, index) : Other(unit, index, show);
            Grid.SetColumn(part, index);
            row.Children.Add(part);
        }
        Content = row;
        // The row has to have all of its text when it chooses the size.
        Update();
        SizeChanged += (_, args) => Fit(args.NewSize.Width);
        this.Follow(session, name =>
        {
            if (name is null or nameof(ExamSession.Current) or nameof(ExamSession.Responses) or nameof(ExamSession.Flagged)) Update();
        });
    }

    private void Fit(double width)
    {
        if (width == fitted || width == 0) return;
        fitted = width;
        foreach (var ratio in Ratios)
        {
            foreach (var label in labels) label.FontSize = theme.Points * ratio;
            row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (row.DesiredSize.Width <= width) break;
        }
        InvalidateMeasure();
    }

    private TextBlock Label(string text, Func<ExamTheme.Palette, uint>? color = null)
    {
        var label = theme.Label(text, color: color ?? (palette => palette.Navigation));
        labels.Add(label);
        return label;
    }

    private Button Other(ExamUnit unit, int index, Action<int> show)
    {
        var progress = Label("", color => color.Faint);
        others.Add((index, unit.Questions.Count(), progress));
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(14, 0, 14, 0), Children = { Label($"Part {unit.Part}"), progress } };
        var button = ExamTheme.Button(content, $"Part {unit.Part}", () => show(index), $"part-{index + 1}");
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.VerticalAlignment = VerticalAlignment.Stretch;
        return button;
    }

    private StackPanel Active(ExamUnit unit, int index)
    {
        var title = Label($"Part {unit.Part}");
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(20, 0, 28, 0);
        var part = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Grid { Children = { Track(theme[color => color.Track]), title } } } };
        foreach (var marker in session.Markers(index))
        {
            var cell = new ExamCell(theme, Label(marker.Label), Track(theme[color => color.Track]));
            var toggle = OptionToggles.Create("part-navigation", L.T("Question %@", marker.Label), $"number-{marker.Id}", () => session.GoTo(marker.Id));
            toggle.Style = Styles.Find("ExamToggleStyle");
            toggle.Content = cell.Content;
            cell.Toggle = toggle;
            cells.Add((marker, cell));
            part.Children.Add(toggle);
        }
        arrows = new ArrowRow(part);
        return part;
    }

    /// <summary>The line above a question number, which changes its colour once answered.</summary>
    private static Border Track(Brush brush) => new() { Height = 3, Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Top, Background = brush };

    private void Update()
    {
        foreach (var (marker, cell) in cells)
        {
            var isAnswered = session.IsAnswered(marker);
            var isFlagged = marker.Numbers.Any(session.Flagged.Contains);
            cell.Show(session.Current is { } current && marker.Numbers.Contains(current), isAnswered, isFlagged);
            AutomationProperties.SetItemStatus(cell.Toggle, CoreMethods.AnswerState(isAnswered, isFlagged));
        }
        arrows?.Show([.. cells.Select(item => item.Cell.Toggle)], cells.Find(item => session.Current is { } current && item.Marker.Numbers.Contains(current)).Cell?.Toggle);
        foreach (var (index, count, progress) in others)
        {
            var text = $"{session.AnsweredCountIn(index)} of {count}";
            if (progress.Text == text) continue;
            progress.Text = text;
            // A longer text may need another size.
            fitted = 0;
        }
        Fit(ActualWidth);
    }

    private sealed class ExamCell
    {
        private readonly ExamTheme theme;
        private readonly TextBlock label;
        private readonly Border track, frame;
        private readonly Microsoft.UI.Xaml.Shapes.Ellipse flag;

        public ExamCell(ExamTheme theme, TextBlock label, Border track)
        {
            this.theme = theme;
            this.label = label;
            this.track = track;
            frame = new Border { Child = label, Padding = new Thickness(3, 2, 3, 2), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
            flag = new() { Width = 7, Height = 7, Fill = new SolidColorBrush(Microsoft.UI.Colors.Orange), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -2, -2, 0) };
            Content = new Grid { Background = ExamTheme.Transparent, Children = { track, new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { frame, flag } } } };
        }

        public Grid Content { get; }
        public Microsoft.UI.Xaml.Controls.Primitives.ToggleButton Toggle { get; set; } = null!;

        public void Show(bool isCurrent, bool isAnswered, bool isFlagged)
        {
            Toggle.Show(isCurrent);
            label.FontWeight = isCurrent ? FontWeights.Bold : FontWeights.Normal;
            frame.BorderBrush = isCurrent ? theme[color => color.Accent] : ExamTheme.Transparent;
            track.Background = theme[color => isAnswered ? color.Answered : color.Track];
            flag.Visibility = Controls.Visible(isFlagged);
        }
    }
}
