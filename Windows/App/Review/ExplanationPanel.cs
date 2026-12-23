using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Review;

/// <summary>The score and the explanations of the current question, on the right of a review.</summary>
internal static class ExplanationPanel
{
    public static ScrollViewer Create(QuestionContext context)
    {
        var column = new StackPanel { Spacing = 16, Padding = new Thickness(16) };
        var page = Scrolling.Page(column, "explanations", L.T("Explanation"));
        context.Follow(name =>
        {
            if (name is not (null or nameof(ExamSession.Current))) return;
            var hadFocus = column.ContainsFocus();
            column.Children.Clear();
            if (context.Run.ShowsScore && context.Session.Grade is { } grade)
            {
                column.Children.Add(Score(context, grade));
                column.Children.Add(new Border { Style = Styles.Find("HorizontalDividerStyle") });
            }
            if (context.Session.Current is { } number && context.Session.Question(number) is { } question)
            {
                foreach (var part in Details(context, question, takesFocus: hadFocus)) column.Children.Add(part);
            }
            else
            {
                column.Children.Add(new MessageView("\uE721", L.T("Select a Question"), L.T("Click a question number to see its explanation.")));
            }
            page.ChangeView(null, 0, null, disableAnimation: true);
        });
        return page;
    }

    private static StackPanel Score(QuestionContext context, UnitGrade grade)
    {
        var score = new TextBlock { Text = $"{grade.Correct} / {grade.Total}", Style = Styles.Find("TitleTextBlockStyle") };
        AutomationProperties.SetAutomationId(score, "score");
        var column = new StackPanel { Spacing = 4, Children = { score, Text(context, L.T("Time used: %@", Clock.Text(context.Session.Elapsed)), "SecondaryTextStyle") } };
        if (context.Run.Band is { } band)
        {
            var estimate = Text(context, L.T("Estimated band %@", Labels.Band(band)));
            estimate.FontWeight = FontWeights.SemiBold;
            column.Children.Add(estimate);
            column.Children.Add(new TextBlock { Text = L.T("Estimated from a widely used public conversion table, for reference only."), Style = Styles.Find("SecondaryTextStyle"), FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }
        return column;
    }

    /// <param name="takesFocus">For someone who goes from question to question with the keyboard. In full screen, WinUI would choose the button that leaves the review.</param>
    private static IEnumerable<FrameworkElement> Details(QuestionContext context, Question question, bool takesFocus)
    {
        var title = Text(context, L.T("Question %lld", question.Number));
        title.FontWeight = FontWeights.SemiBold;
        var heading = new StackPanel { Spacing = 8, Children = { title, Blanks.Badge(context, question.Number) } };
        if (question.EvidenceRange is not null)
        {
            var locate = Controls.Button(L.T("Find in Text"), () => context.Run.Locate(question), id: "locate");
            locate.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new FontIcon { Glyph = "\uE721", FontSize = 14 }, new TextBlock { Text = L.T("Find in Text") } } };
            AutomationProperties.SetName(locate, L.T("Find in Text"));
            if (takesFocus) locate.FocusWhenLoaded();
            heading.Children.Add(locate);
        }
        yield return heading;
        if (question.Explanations.Count == 0) yield return Text(context, L.T("There is no explanation for this question."), "SecondaryTextStyle");
        foreach (var explanation in question.Explanations) yield return Card(context, explanation);
    }

    private static Border Card(QuestionContext context, Explanation explanation)
    {
        var (card, label, glyph) = explanation.Kind switch
        {
            ExplanationKind.Quote => ("QuoteCardStyle", "CorrectTextStyle", "\uE9B2"),
            ExplanationKind.Trap => ("TrapCardStyle", "CautionTextStyle", "\uE7BA"),
            _ => ("AnalysisCardStyle", "AccentTextStyle", "\uE82F"),
        };
        var title = new TextBlock { Text = explanation.Kind.Label, Style = Styles.Find(label), FontSize = 12, FontWeight = FontWeights.SemiBold };
        var icon = new TextBlock { Text = glyph, Style = Styles.Find(label), FontSize = 12, FontFamily = Styles.Symbols, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var text = Text(context, explanation.Text);
        text.IsTextSelectionEnabled = true;
        // The empty space beside it doesn't need the cursor for text.
        text.HorizontalAlignment = HorizontalAlignment.Left;
        return new Border
        {
            Style = Styles.Find(card),
            Child = new StackPanel { Spacing = 4, Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { icon, title } }, text } },
        };
    }

    private static TextBlock Text(QuestionContext context, string text, string? style = null)
    {
        var block = new TextBlock { Text = text, FontSize = context.Size, TextWrapping = TextWrapping.Wrap };
        if (style is not null) block.Style = Styles.Find(style);
        return block;
    }
}
