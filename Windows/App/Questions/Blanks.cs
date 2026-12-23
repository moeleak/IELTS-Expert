using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Questions;

/// <summary>The blanks between the words, and what replaces them in a review.</summary>
internal static class Blanks
{
    public static FrameworkElement Create(QuestionContext context, int number, TextLook look)
    {
        if (context.Session.IsReview) return Badge(context, number, look);
        if (context.Theme is null)
        {
            var field = new AnswerBox { Width = 150, FontSize = look.Size, TextAlignment = TextAlignment.Center, MinHeight = 0 };
            look.PutInLine(field, Math.Max(32, Math.Round(look.Size * 1.4 + 12)));
            AutomationProperties.SetAutomationId(field, $"blank-{number}");
            AutomationProperties.SetName(field, L.T("Question %lld", number));
            void ShowNumber() => field.PlaceholderText = field.HasCursor ? "" : $"{number}";
            field.GotFocus += (_, _) => ShowNumber();
            field.LostFocus += (_, _) => ShowNumber();
            ShowNumber();
            Connect(context, number, field);
            return field;
        }
        var blank = new ExamBlank(number, look);
        Connect(context, number, blank.Input);
        context.Follow(name => { if (name is null or nameof(ExamSession.Current)) blank.IsCurrent = context.Session.Current == number; });
        return blank;
    }

    private static void Connect(QuestionContext context, int number, AnswerBox field)
    {
        var session = context.Session;
        context.Fields[number] = field;
        field.TextChanged += (_, _) => session.Type(field.Text, number, field.HasCursor);
        field.GotFocus += (_, _) => { if (!context.IsRestoringFocus) session.Current = number; };
        field.Submitted += () => session.Move(1, number);
        context.Follow(name =>
        {
            // While someone types, the field is ahead of the session.
            if (name is null or nameof(ExamSession.Responses) && !field.HasCursor && field.Text != session.Response(number)) field.Text = session.Response(number);
        });
    }

    /// <summary>The user's answer, plus the correct one when it is wrong.</summary>
    /// <param name="look">Null outside of a line of text.</param>
    public static FrameworkElement Badge(QuestionContext context, int number, TextLook? look = null)
    {
        var session = context.Session;
        var isCorrect = session.Grade?.Results.GetValueOrDefault(number) == true;
        var response = session.Response(number);
        var size = look?.Size ?? context.Size;
        TextBlock Label(string text, string style) => new() { Text = text, Style = Styles.Find(style), FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(new TextBlock { Text = $"{number}", Style = Styles.Find("BadgeNumberStyle"), VerticalAlignment = VerticalAlignment.Center });
        var answer = Label(response.Length == 0 ? L.T("Not answered") : response, response.Length == 0 ? "SecondaryTextStyle" : isCorrect ? "CorrectTextStyle" : "WrongTextStyle");
        if (response.Length > 0 && !isCorrect) answer.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
        answer.MaxWidth = 240;
        row.Children.Add(answer);
        if (!isCorrect && session.Question(number) is { } question)
        {
            var solution = Label(string.Join(" / ", question.Answers), "CorrectTextStyle");
            solution.FontWeight = FontWeights.SemiBold;
            solution.MaxWidth = 320;
            row.Children.Add(solution);
        }
        var button = new Button { Content = row, Style = Styles.Find(isCorrect ? "CorrectBadgeStyle" : "WrongBadgeStyle"), HorizontalAlignment = HorizontalAlignment.Left };
        look?.PutInLine(button, Math.Round(size * 1.4 + 8));
        button.Click += (_, _) => session.Current = number;
        AutomationProperties.SetAutomationId(button, $"answer-{number}");
        AutomationProperties.SetName(button, isCorrect ? L.T("Question %lld, correct", number) : L.T("Question %lld, incorrect", number));
        // Long answers are cut off in the line.
        ToolTipService.SetToolTip(button, string.Join('\n', row.Children.OfType<TextBlock>().Skip(1).Select(label => label.Text)));
        context.Follow(name => { if (name is null or nameof(ExamSession.Current)) button.BorderThickness = new Thickness(session.Current == number ? 1.5 : 0); });
        return button;
    }
}
