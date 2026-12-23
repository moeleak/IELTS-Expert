using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Text;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Questions;

/// <summary>Questions that are answered by choosing one or more options.</summary>
/// <remarks>The text of an option lies on top of its button instead of inside. It can be annotated there even when the option can't be chosen.</remarks>
internal static class Choices
{
    /// <summary>The middle of a radio button or checkbox in its row.</summary>
    private const double NativeMiddle = 16;

    /// <summary>What an option shows, and what a click on it does.</summary>
    private sealed record Choice(Option Option, string Anchor, string Id, string? Group, Func<bool> IsChosen, Func<bool> CanChoose, Func<OptionMark> Mark, Action Choose);

    public static FrameworkElement Single(QuestionContext context, QuestionGroup group, Question question, bool isJudgement)
    {
        var session = context.Session;
        var choices = question.Options.Select(option => new Choice(
            // TRUE and FALSE are all there is; their letters don't matter to anyone.
            isJudgement && option.Text.Length > 0 ? new Option { Label = option.Text, Text = "" } : option,
            $"{question.Id}/option/{option.Label}", $"option-{question.Number}-{option.Label}", context.GroupName(question.Id),
            () => session.Response(question.Number) == option.Label, () => !session.IsReview, () => session.Mark(option.Label, question, group),
            () => session.Choose(question.Number, option.Label, canClear: context.Theme is null)));
        var view = new StackPanel { Spacing = context.Theme is null ? 6 : 8, Children = { Prompt(context, question), Rows(context, [.. choices], showsLetters: group.ShowsOptionLetters() && !isJudgement) } };
        context.Places[question.Number] = view;
        return view;
    }

    public static FrameworkElement Multiple(QuestionContext context, QuestionGroup group, IReadOnlyList<Inline> stem, IReadOnlyList<Option> options)
    {
        var session = context.Session;
        var numbers = group.Questions.Select(question => question.Number).ToList();
        var choices = options.Select(option => new Choice(
            option, $"{group.Id}/option/{option.Label}", $"option-{numbers[0]}-{option.Label}", null,
            () => session.ChosenLabels(group).Contains(option.Label), () => session.CanToggle(option.Label, group), () => session.Mark(option.Label, group.Questions[0], group),
            () => session.Toggle(option.Label, group)));
        var text = context.Text(new TextContent(stem), $"{group.Id}/stem");
        var view = new StackPanel
        {
            Spacing = context.Theme is null ? 6 : 8,
            Children = { text.WithLeading(Numbers.Create(context, numbers), context.Theme is null ? 8 : 4), Rows(context, [.. choices], group.ShowsOptionLetters()) },
        };
        context.Places[numbers[0]] = view;
        if (context.Theme is not null || session.IsReview) return view;
        var amount = new TextBlock { FontSize = 12, Style = Styles.Find("SecondaryTextStyle"), Margin = new Thickness(36, 0, 0, 0) };
        context.Follow(name => { if (name is null or nameof(ExamSession.Responses)) amount.Text = L.T("%lld / %lld selected", session.ChosenLabels(group).Count, numbers.Count); });
        view.Children.Add(amount);
        return view;
    }

    public static FrameworkElement Prompt(QuestionContext context, Question question) =>
        context.Text(new TextContent(question.Prompt), $"{question.Id}/prompt").WithLeading(Numbers.Create(context, [question.Number]), context.Theme is null ? 8 : 4);

    private static StackPanel Rows(QuestionContext context, IReadOnlyList<Choice> choices, bool showsLetters)
    {
        var rows = new StackPanel { Spacing = 1 };
        foreach (var (index, choice) in choices.Index())
        {
            rows.Children.Add(context.Theme is { } theme
                ? ExamRow(context, theme, choice, showsLetters, isFirst: index == 0, isLast: index == choices.Count - 1)
                : NativeRow(context, choice));
        }
        if (context.Theme is null) rows.Margin = new Thickness(28, 0, 0, 0);
        return rows;
    }

    // MARK: Exam style

    /// <summary>The whole row changes its colour when chosen. The outer corners of the list are rounded.</summary>
    private static Grid ExamRow(QuestionContext context, ExamTheme theme, Choice choice, bool showsLetters, bool isFirst, bool isLast)
    {
        const double above = 11, before = 13;
        var option = choice.Option;
        var letter = showsLetters && option.Text.Length > 0 && option.Text != option.Label ? option.Label : null;
        var text = context.Text(new TextContent(option.Text.Length == 0 ? option.Label : option.Text), choice.Anchor);
        text.IsOption = true;
        var middle = above + text.FirstLineMiddle;
        var mark = new ExamMark(theme, isMultiple: choice.Group is null) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        mark.Margin = new Thickness(before, middle - mark.Height / 2, 0, 0);
        var toggle = OptionToggles.Create(choice.Group, letter is null ? option.ExamTitle(showsLetter: false) : option.FullTitle(), choice.Id, choice.Choose);
        toggle.Style = Styles.Find("ExamToggleStyle");
        toggle.Content = mark;

        text.Margin = new Thickness(0, above, 10, above);
        var row = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions = { new() { Width = new GridLength(before + mark.Width) }, new() { Width = GridLength.Auto }, new() },
            CornerRadius = new CornerRadius(isFirst ? 3 : 0, isFirst ? 3 : 0, isLast ? 3 : 0, isLast ? 3 : 0),
            Children = { toggle, text },
        };
        Grid.SetColumnSpan(toggle, 3);
        Grid.SetColumn(text, letter is null ? 1 : 2);
        Grid.SetColumnSpan(text, letter is null ? 2 : 1);
        if (letter is not null)
        {
            var label = Beside(theme.Label(letter), text, middle);
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
        }

        var isHovering = false;
        void Paint() => row.Background = choice.IsChosen() ? theme[color => color.Selected] : isHovering && choice.CanChoose() ? theme[color => color.Hover] : ExamTheme.Transparent;
        void Hover(bool value)
        {
            isHovering = value;
            Paint();
        }
        row.PointerEntered += (_, _) => Hover(true);
        row.PointerExited += (_, _) => Hover(false);
        row.PointerCanceled += (_, _) => Hover(false);
        context.Follow(name =>
        {
            if (name is not (null or nameof(ExamSession.Responses))) return;
            Show(choice, toggle, text);
            mark.Show(choice.IsChosen());
            row.Opacity = choice.CanChoose() ? 1 : 0.5;
            Paint();
        });
        return row;
    }

    // MARK: Native appearance

    private static Border NativeRow(QuestionContext context, Choice choice)
    {
        var option = choice.Option;
        var toggle = OptionToggles.Create(choice.Group, option.FullTitle(), choice.Id, choice.Choose);
        toggle.MinWidth = 0;
        toggle.Margin = new Thickness(8, 0, 8, 0);
        var row = new Grid { ColumnSpacing = 8, MinHeight = 32, ColumnDefinitions = { new() { Width = new GridLength(28) }, new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } }, Children = { toggle } };
        Grid.SetColumnSpan(toggle, 4);
        // The same look as the text, so that both are on the same line.
        var look = context.Look();
        var label = new TextBlock { Text = option.Label, FontFamily = look.Font, FontSize = look.Size, FontWeight = FontWeights.SemiBold, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, NativeMiddle - look.Line.Height / 2, 0, 0) };
        AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
        Grid.SetColumn(label, 1);
        row.Children.Add(label);
        AnnotatedText? text = null;
        if (option.Text.Length > 0 && option.Text != option.Label)
        {
            text = context.Text(new TextContent(option.Text), choice.Anchor);
            text.IsOption = !context.Session.IsReview;
            text.Margin = new Thickness(0, NativeMiddle - text.FirstLineMiddle, 0, 6);
            Grid.SetColumn(text, 2);
            row.Children.Add(text);
        }
        // Tells right from wrong without the colours.
        var icon = new FontIcon { FontSize = 14, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, NativeMiddle - 7, 12, 0), IsHitTestVisible = false };
        Grid.SetColumn(icon, 3);
        row.Children.Add(icon);
        var frame = new Border { Child = row };
        context.Follow(name =>
        {
            if (name is not (null or nameof(ExamSession.Responses))) return;
            Show(choice, toggle, text);
            var mark = choice.Mark();
            icon.Glyph = mark == OptionMark.Wrong ? "\uE711" : "\uE73E";
            icon.Visibility = Controls.Visible(mark is OptionMark.Correct or OptionMark.Wrong);
            frame.Style = Styles.Find(mark switch
            {
                OptionMark.Correct => "CorrectOptionStyle",
                OptionMark.Wrong => "WrongOptionStyle",
                _ => choice.IsChosen() ? "ChosenOptionStyle" : "OptionStyle",
            });
            AutomationProperties.SetHelpText(toggle, mark switch { OptionMark.Correct => L.T("Correct"), OptionMark.Wrong => L.T("Incorrect"), _ => "" });
        });
        return frame;
    }

    /// <summary>One line per question with letters to click.</summary>
    public static FrameworkElement Letters(QuestionContext context, QuestionGroup group, Question question, IReadOnlyList<Option> options)
    {
        var session = context.Session;
        var letters = new CommunityToolkit.WinUI.Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6, Margin = new Thickness(36, 0, 0, 0) };
        foreach (var option in options)
        {
            if (session.IsReview)
            {
                letters.Children.Add(MarkedLetter(context, group, question, option));
                continue;
            }
            var letter = new OptionLetter { Content = option.FullTitle(), FontSize = context.Size, MinWidth = 36, Padding = new Thickness(8, 3, 8, 4), Chosen = () => session.Choose(question.Number, option.Label, canClear: true) };
            AutomationProperties.SetName(letter, option.FullTitle());
            AutomationProperties.SetAutomationId(letter, LetterID(question, option));
            context.Follow(name => { if (name is null or nameof(ExamSession.Responses)) letter.Show(session.Response(question.Number) == option.Label); });
            letters.Children.Add(letter);
        }
        var view = new StackPanel { Spacing = 6, Children = { Prompt(context, question), letters } };
        context.Places[question.Number] = view;
        return view;
    }

    private static string LetterID(Question question, Option option) => $"option-{question.Number}-{option.Label}";

    /// <summary>A review shows the letters in the colours of right and wrong. A sign says the same without the colours.</summary>
    private static Border MarkedLetter(QuestionContext context, QuestionGroup group, Question question, Option option)
    {
        var mark = context.Session.Mark(option.Label, question, group);
        var sign = mark switch { OptionMark.Correct => "  ✓", OptionMark.Wrong => "  ✕", _ => "" };
        var text = new TextBlock { Text = option.FullTitle() + sign, FontSize = context.Size, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetAutomationId(text, LetterID(question, option));
        AutomationProperties.SetName(text, context.Session.Response(question.Number) == option.Label ? L.T("Your answer: %@", option.FullTitle()) : option.FullTitle());
        AutomationProperties.SetItemStatus(text, mark switch { OptionMark.Correct => L.T("Correct"), OptionMark.Wrong => L.T("Incorrect"), _ => "" });
        return new Border { Child = text, MinWidth = 36, Padding = new Thickness(8, 4, 8, 5), Style = Styles.Find(mark switch { OptionMark.Correct => "CorrectOptionStyle", OptionMark.Wrong => "WrongOptionStyle", _ => "ChipStyle" }) };
    }

    // MARK: Parts

    private static void Show(Choice choice, ToggleButton toggle, AnnotatedText? text)
    {
        var canChoose = choice.CanChoose();
        toggle.Show(choice.IsChosen());
        toggle.IsEnabled = canChoose;
        // A click on the text chooses the option, too.
        text?.Clicked = canChoose ? choice.Choose : null;
    }

    /// <summary>Puts a letter level with the first line of a text. Clicks go through it to the button.</summary>
    private static TextBlock Beside(TextBlock letter, AnnotatedText text, double middle)
    {
        letter.IsHitTestVisible = false;
        letter.VerticalAlignment = VerticalAlignment.Top;
        letter.Margin = new Thickness(0, middle - text.LineHeight / 2, 0, 0);
        AutomationProperties.SetAccessibilityView(letter, AccessibilityView.Raw);
        return letter;
    }
}
