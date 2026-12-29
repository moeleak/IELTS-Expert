using IELTSExpert.Core;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace IELTSExpert.Questions;

/// <summary>The blanks between the words, and what replaces them in a review.</summary>
internal static class Blanks
{
    public static FrameworkElement Create(QuestionContext context, int number, TextLook look)
    {
        if (context.Session.IsReview) return Badge(context, number, look);
        if (context.Theme is null)
        {
            var field = new AnswerBox { IdealWidth = 150, FontSize = look.Size, TextAlignment = TextAlignment.Center, MinHeight = 0 };
            look.PutInLine(field, look.FieldHeight);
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
        // A table can be numbered down the columns, independently of the order of its cells.
        field.TabIndex = number;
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
    public static FrameworkElement Badge(QuestionContext context, int number, TextLook? look = null) => new AnswerBadge(context, number, look);
}

/// <summary>What replaces a blank in a review. Long answers continue in the next line.</summary>
internal sealed partial class AnswerBadge : UserControl, IInlineControl
{
    private readonly InlineFit? fit;

    public AnswerBadge(QuestionContext context, int number, TextLook? look)
    {
        var session = context.Session;
        var isCorrect = session.Grade?.Results.GetValueOrDefault(number) == true;
        var response = session.Response(number);
        var size = look?.Size ?? context.Size;
        TextBlock Label(string text, string style) => new() { Text = text, Style = Styles.Find(style), FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        var texts = new CommunityToolkit.WinUI.Controls.WrapPanel { HorizontalSpacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var answer = Label(response.Length == 0 ? L.T("Not answered") : response, response.Length == 0 ? "SecondaryTextStyle" : isCorrect ? "CorrectTextStyle" : "WrongTextStyle");
        if (response.Length > 0 && !isCorrect) answer.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
        texts.Children.Add(answer);
        if (!isCorrect && session.Question(number) is { } question)
        {
            var solution = Label(string.Join(" / ", question.Answers), "CorrectTextStyle");
            solution.FontWeight = FontWeights.SemiBold;
            texts.Children.Add(solution);
        }
        var title = new TextBlock { Text = $"{number}", Style = Styles.Find("BadgeNumberStyle"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(texts, 1);
        var row = new Grid { ColumnSpacing = 6, Padding = new Thickness(0, 1, 0, 2), ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { title, texts } };
        var button = new Button { Content = row, Style = Styles.Find(isCorrect ? "CorrectBadgeStyle" : "WrongBadgeStyle"), VerticalAlignment = VerticalAlignment.Stretch };
        button.Click += (_, _) => session.Current = number;
        AutomationProperties.SetAutomationId(button, $"answer-{number}");
        AutomationProperties.SetName(button, isCorrect ? L.T("Question %lld, correct", number) : L.T("Question %lld, incorrect", number));
        context.Follow(name => { if (name is null or nameof(ExamSession.Current)) button.BorderThickness = new Thickness(session.Current == number ? 1.5 : 0); });
        Content = button;
        if (look is null) return;
        fit = new InlineFit(this, look, Math.Ceiling(look.Line.Height + 8), () => HeightChanged?.Invoke());
        row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        fit.Update(row.DesiredSize.Height, isMeasuring: false);
    }

    public event Action? HeightChanged;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (fit is null) return base.MeasureOverride(availableSize);
        var size = base.MeasureOverride(new Size(availableSize.Width, double.PositiveInfinity));
        fit.Update(size.Height, isMeasuring: true);
        return new Size(size.Width, Math.Min(size.Height, availableSize.Height));
    }
}
