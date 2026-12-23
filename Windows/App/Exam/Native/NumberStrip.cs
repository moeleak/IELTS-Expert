using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Exam.Native;

/// <summary>The question numbers at the bottom. A mock exam only expands the current part.</summary>
internal sealed partial class NumberStrip : UserControl
{
    private readonly ExamSession session;
    private readonly StackPanel parts = new() { Orientation = Orientation.Horizontal, Spacing = 16, Padding = new Thickness(16, 10, 16, 10) };
    private readonly Dictionary<int, (OptionRadio Cell, FontIcon Flag, FontIcon Cross)> cells = [];
    private readonly ToggleButton? flag;
    private ArrowRow? arrows;
    private readonly FontIcon flagIcon = new() { Glyph = "\uE7C1", FontSize = 14 };

    public NumberStrip(ExamSession session)
    {
        this.session = session;
        IsTabStop = false;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        if (!session.IsReview)
        {
            flag = new ToggleButton { Height = 32, AllowFocusOnInteraction = false, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { flagIcon, new TextBlock { Text = L.T("Flag") } } } };
            flag.Click += (_, _) => { if (session.Current is { } current) session.ToggleFlag(current); };
            AutomationProperties.SetAutomationId(flag, "flag");
            AutomationProperties.SetName(flag, L.T("Flag"));
            ToolTipService.SetToolTip(flag, L.T("Flag this question to check later (Ctrl+D)"));
            buttons.Children.Add(flag);
        }
        buttons.Children.Add(Step("\uE76B", L.T("Previous Question"), -1, "previous"));
        buttons.Children.Add(Step("\uE76C", L.T("Next Question"), 1, "next"));
        Grid.SetColumn(buttons, 1);
        Content = new Grid
        {
            ColumnDefinitions = { new(), new() { Width = GridLength.Auto } },
            Children =
            {
                new ScrollViewer { Content = parts, IsTabStop = false, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled },
                buttons,
            },
        };
        this.Follow(session, name =>
        {
            if (name is null or nameof(ExamSession.UnitIndex)) ShowParts();
            if (name is null or nameof(ExamSession.UnitIndex) or nameof(ExamSession.Current) or nameof(ExamSession.Responses) or nameof(ExamSession.Flagged)) Update();
            if (name == nameof(ExamSession.Current) && session.Current is { } current && cells.TryGetValue(current, out var item)) item.Cell.StartBringIntoView();
        });
    }

    private Button Step(string glyph, string title, int offset, string id)
    {
        var button = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 12 }, Width = 36, Height = 32, Padding = default, AllowFocusOnInteraction = false };
        button.Click += (_, _) => session.Move(offset);
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, title);
        ToolTipService.SetToolTip(button, title);
        return button;
    }

    private void ShowParts()
    {
        parts.Children.Clear();
        cells.Clear();
        foreach (var (index, unit) in session.Units.Index())
        {
            var name = $"{session.Subject.PartName} {unit.Part}";
            if (index != session.UnitIndex)
            {
                var total = unit.Questions.Count();
                parts.Children.Add(Controls.Button($"{name}  {session.AnsweredCountIn(unit)}/{total}", () => session.ShowUnit(index), id: $"part-{index + 1}"));
                continue;
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            arrows = new ArrowRow(row);
            if (session.Units.Count > 1) row.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            foreach (var question in unit.Questions) row.Children.Add(Cell(question.Number));
            parts.Children.Add(row);
        }
    }

    private OptionRadio Cell(int number)
    {
        var flagged = new FontIcon { Glyph = "\uEB4B", FontSize = 9, Style = Styles.Find("FlagIconStyle"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 1, 0) };
        // Tells wrong from right without the colours.
        var cross = new FontIcon { Glyph = "\uE711", FontSize = 7, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 2, 2) };
        AutomationProperties.SetAccessibilityView(flagged, AccessibilityView.Raw);
        AutomationProperties.SetAccessibilityView(cross, AccessibilityView.Raw);
        var cell = (OptionRadio)OptionToggles.Create("number-strip", L.T("Question %lld", number), $"number-{number}", () => session.GoTo(number));
        cell.AllowFocusOnInteraction = false;
        cell.Content = new Grid { Children = { new TextBlock { Text = $"{number}", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, flagged, cross } };
        cells[number] = (cell, flagged, cross);
        return cell;
    }

    private void Update()
    {
        foreach (var (number, (cell, flagged, cross)) in cells)
        {
            var isCorrect = session.Grade?.Results.GetValueOrDefault(number);
            var isFlagged = session.Flagged.Contains(number);
            cell.Style = Styles.Find(isCorrect switch
            {
                true => "CorrectCellStyle",
                false => "WrongCellStyle",
                null when session.IsAnswered(number) => "AnsweredCellStyle",
                null => "NumberCellStyle",
            });
            cell.Show(session.Current == number);
            cell.BorderThickness = new Thickness(session.Current == number ? 2 : 0);
            flagged.Visibility = Controls.Visible(isFlagged);
            cross.Visibility = Controls.Visible(isCorrect == false);
            AutomationProperties.SetItemStatus(cell, isCorrect switch
            {
                true => L.T("Correct"),
                false => L.T("Incorrect"),
                null => Labels.AnswerState(session.IsAnswered(number), isFlagged),
            });
        }
        arrows?.Show([.. cells.OrderBy(item => item.Key).Select(item => item.Value.Cell)], session.Current is { } shown ? cells.GetValueOrDefault(shown).Cell : null);
        if (flag is null) return;
        var isCurrentFlagged = session.Current is { } current && session.Flagged.Contains(current);
        flag.IsEnabled = session.Current is not null;
        flag.IsChecked = isCurrentFlagged;
        flagIcon.Glyph = isCurrentFlagged ? "\uEB4B" : "\uE7C1";
    }
}
