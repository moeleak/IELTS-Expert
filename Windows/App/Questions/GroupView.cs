using IELTSExpert.Core;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace IELTSExpert.Questions;

/// <summary>A group of questions with its instructions, in the exam style or the native appearance.</summary>
internal static class GroupView
{
    public static FrameworkElement Create(QuestionContext context, QuestionGroup group)
    {
        var theme = context.Theme;
        var heading = theme?.Label(group.Range, isBold: true) ?? new TextBlock { Text = group.Range, FontSize = context.Size + 2, FontWeight = FontWeights.SemiBold };
        heading.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        var introduction = new StackPanel { Spacing = theme is null ? 4 : 9, Children = { heading, context.Text(TextContent.From(group.Instructions), $"{group.Id}/instructions", TextRole.Instructions) } };
        var view = new StackPanel { Spacing = theme is null ? 14 : 20, Children = { introduction } };
        if (theme is not null && group.Body is QuestionBody.Labelling { Image: { } map, Options: var letters })
        {
            // The exam puts the map on the left and the answers on the right; stack them when there is no room.
            view.Children.Add(new AdaptivePair(Image(context, map), Matrix(context, theme, group, letters))
            {
                MinimumWidth = 560 + 32 + 480,
                Widths = room => (560, room - 560),
                ColumnSpacing = 32,
                RowSpacing = 20,
            });
            return view;
        }
        if (group.Image is { } image) view.Children.Add(Image(context, image));
        foreach (var part in Body(context, group)) view.Children.Add(part);
        return view;
    }

    private static PackImage Image(QuestionContext context, string path) => new(context.Pack, path, corner: context.Theme is null ? 8 : 0) { MaxWidth = 640, MaxHeight = context.Theme is null ? 520 : double.PositiveInfinity };

    private static IEnumerable<FrameworkElement> Body(QuestionContext context, QuestionGroup group)
    {
        switch (group.Body)
        {
            case QuestionBody.Completion completion:
                if (Title(context, group, group.Title ?? group.Subtitle) is { } title) yield return title;
                var blanks = Blocks.Create(context, completion.Content, $"{group.Id}/content", (number, look) =>
                {
                    var blank = Blanks.Create(context, number, look);
                    context.Places[number] = blank;
                    return blank;
                });
                // Keep the fields' tab indices local to this group.
                blanks.TabFocusNavigation = KeyboardNavigationMode.Local;
                yield return blanks;
                break;
            case QuestionBody.SingleChoice choice:
                var questions = new StackPanel { Spacing = context.Theme is null ? 20 : 26 };
                foreach (var question in group.Questions) questions.Children.Add(Choices.Single(context, group, question, choice.Judgement));
                yield return questions;
                break;
            case QuestionBody.MultiChoice choice:
                yield return Choices.Multiple(context, group, choice.Stem, choice.Options);
                break;
            case QuestionBody.Matching { Content: var matching }:
                yield return Matching(context, group, matching);
                break;
            case QuestionBody.Labelling labelling when context.Theme is { } theme:
                yield return Matrix(context, theme, group, labelling.Options);
                break;
            case QuestionBody.Labelling labelling:
                var rows = new StackPanel { Spacing = 14 };
                foreach (var question in group.Questions) rows.Children.Add(Choices.Letters(context, question, labelling.Options));
                yield return rows;
                break;
        }
    }

    private static FrameworkElement? Title(QuestionContext context, QuestionGroup group, string? title) =>
        title is null ? null : context.Text(TextContent.From(title), $"{group.Id}/title", TextRole.Title);

    // MARK: Matching

    /// <summary>With enough width, questions and options are side by side to shorten the way.</summary>
    private static FrameworkElement Matching(QuestionContext context, QuestionGroup group, MatchingContent matching)
    {
        var bank = OptionBanks.Create(context, group, matching);
        // The gaps are above the paragraphs in the passage on the left.
        if (context.Theme is not null && context.Session.IsInPassage(group)) return bank;
        var slots = new StackPanel { Spacing = 8 };
        if (Title(context, group, group.Title) is { } title) slots.Children.Add(title);
        slots.Children.Add(Blocks.Create(context, matching.Content, $"{group.Id}/content", (number, look) => Slots.Create(context, group, matching, number, look)));
        if (context.Theme is null)
        {
            return new AdaptivePair(slots, bank)
            {
                MinimumWidth = 320 + 24 + 260,
                Widths = room => (room - 260, 260),
                ColumnSpacing = 24,
                RowSpacing = 16,
                IsReversed = true,
            };
        }
        return new AdaptivePair(slots, bank)
        {
            MinimumWidth = 560 + 40 + 320,
            Widths = room =>
            {
                var right = Math.Clamp(room / 2, 200, 420);
                return (Math.Clamp(room - right, 380, 720), right);
            },
            ColumnSpacing = 40,
            RowSpacing = 24,
        };
    }

    // MARK: Maps and paragraphs

    /// <summary>A table of radio buttons with letters as columns and questions as rows.</summary>
    private static SpanTable Matrix(QuestionContext context, ExamTheme theme, QuestionGroup group, IReadOnlyList<Option> options)
    {
        var session = context.Session;
        var table = new SpanTable(options.Count + 1, group.Questions.Length + 1, minimumWidth: 30, line: 1) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        void Add(FrameworkElement content, int row, int column, Thickness padding)
        {
            var cell = Blocks.Cell(context, content, new Thickness(1));
            cell.Padding = padding;
            table.Add(cell, new CellPlacement(row, column, RowSpan: 1, ColumnSpan: 1));
        }

        Add(new Grid(), 0, 0, default);
        foreach (var (column, option) in options.Index())
        {
            var letter = theme.Label(option.FullTitle(), isBold: true);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            Add(letter, 0, column + 1, new Thickness(6));
        }
        foreach (var (row, question) in group.Questions.Index())
        {
            var prompt = Choices.Prompt(context, question);
            prompt.VerticalAlignment = VerticalAlignment.Center;
            context.Places[question.Number] = prompt;
            Add(prompt, row + 1, 0, new Thickness(6));
            foreach (var (column, option) in options.Index())
            {
                var mark = new ExamMark(theme, isMultiple: false) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7) };
                var toggle = OptionToggles.Create(context.GroupName(question.Id), $"{question.Number} {option.FullTitle()}", $"option-{question.Number}-{option.Label}", () => session.Choose(question.Number, option.Label, canClear: false));
                toggle.Style = Styles.Find("ExamToggleStyle");
                toggle.Content = mark;
                context.Follow(name =>
                {
                    if (name is not (null or nameof(ExamSession.Responses))) return;
                    var isChosen = session.Response(question.Number) == option.Label;
                    toggle.Show(isChosen);
                    mark.Show(isChosen);
                });
                Add(toggle, row + 1, column + 1, default);
            }
        }
        return table;
    }
}
