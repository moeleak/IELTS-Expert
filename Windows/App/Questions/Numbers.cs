using IELTSExpert.Core;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Questions;

/// <summary>The number in front of a question.</summary>
internal static class Numbers
{
    /// <summary>It has a fixed height, so that it can be put level with the first line of the question.</summary>
    /// <param name="numbers">Several for a multiple-choice question.</param>
    public static FrameworkElement Create(QuestionContext context, IReadOnlyList<int> numbers)
    {
        if (context.Theme is not null) return ExamNumber(context, context.Session.Markers(context.Session.UnitIndex).First(marker => marker.Numbers.Contains(numbers[0])));
        var height = Math.Max(Math.Round(context.Size * 1.6), Math.Ceiling(context.Look().Line.Height + 3));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Height = height };
        foreach (var number in numbers) row.Children.Add(NativeNumber(context, number, height));
        return row;
    }

    /// <summary>The current question has a blue frame.</summary>
    private static Border ExamNumber(QuestionContext context, QuestionMarker marker)
    {
        var theme = context.Theme!;
        var label = theme.Label(marker.Label, isBold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetName(label, L.T("Question %@", marker.Label));
        var frame = new Border { Child = label, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3), Padding = new Thickness(2, 0, 2, 0), MinWidth = 29 * theme.Scale, Height = Math.Max(Math.Round(theme.Points * 1.5), Math.Ceiling(context.Look().Line.Height + 4)) };
        context.Follow(name =>
        {
            if (name is null or nameof(ExamSession.Current)) frame.BorderBrush = context.Session.Current is { } current && marker.Numbers.Contains(current) ? theme[color => color.Accent] : ExamTheme.Transparent;
        });
        return frame;
    }

    private static Button NativeNumber(QuestionContext context, int number, double height)
    {
        var button = new Button { Content = $"{number}", FontSize = context.Size, Height = height, AllowFocusOnInteraction = false, IsTabStop = false };
        button.Click += (_, _) => context.Session.Current = number;
        AutomationProperties.SetName(button, L.T("Question %lld", number));
        // The options say the same, and the numbers at the bottom do the same.
        AutomationProperties.SetAccessibilityView(button, AccessibilityView.Raw);
        context.Follow(name =>
        {
            if (name is null or nameof(ExamSession.Current)) button.Style = Styles.Find(context.Session.Current == number ? "CurrentNumberStyle" : "QuestionNumberStyle");
        });
        return button;
    }
}
