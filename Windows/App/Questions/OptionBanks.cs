using IELTSExpert.Core;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Questions;

/// <summary>The lists of options that are dragged into gaps.</summary>
internal static class OptionBanks
{
    public static FrameworkElement Create(QuestionContext context, QuestionGroup group, MatchingContent matching) =>
        context.Theme is { } theme ? Exam(context, theme, group, matching) : Native(context, group, matching);

    private static string Id(QuestionGroup group, Option option) => $"chip-{group.Questions[0].Number}-{option.Label}";

    // MARK: Exam style

    /// <summary>An option that can be used only once leaves an empty space behind.</summary>
    private static StackPanel Exam(QuestionContext context, ExamTheme theme, QuestionGroup group, MatchingContent matching)
    {
        var session = context.Session;
        // The background makes the whole list a place to drop an option.
        var list = new StackPanel { Spacing = 9, MinWidth = 120, MinHeight = 60, Background = ExamTheme.Transparent };
        if (group.Subtitle is { } title)
        {
            var heading = theme.Label(title, isBold: true);
            heading.TextWrapping = TextWrapping.Wrap;
            list.Children.Add(heading);
        }
        foreach (var option in matching.Options)
        {
            var chip = new TapTarget { HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(chip, Id(group, option));
            AutomationProperties.SetName(chip, option.ExamTitle(context.Session.ShowsOptionLetters(group)));
            chip.Activated = () => session.TapOption(option.Label, group);
            context.Drag.AddSource(chip, () => new OptionPayload(group.Id, option.Label), () => ExamChip(context, group, matching, option, isPicked: true), chip.Activated);
            context.Follow(name =>
            {
                if (name is null or nameof(ExamSession.Picked))
                {
                    chip.IsPicked = session.IsPicked(option.Label, group);
                    chip.Content = ExamChip(context, group, matching, option, chip.IsPicked.Value);
                }
                if (name is not (null or nameof(ExamSession.Responses))) return;
                var isUsed = !matching.Reusable && session.ChosenLabels(group).Contains(option.Label);
                chip.Opacity = isUsed ? 0 : 1;
                chip.IsHitTestVisible = chip.IsTabStop = !isUsed;
                AutomationProperties.SetAccessibilityView(chip, isUsed ? AccessibilityView.Raw : AccessibilityView.Content);
            });
            list.Children.Add(chip);
        }
        context.Drag.AddTarget(list, payload => session.CanReturn(payload, group), payload => session.Return(payload, group), _ => { });
        return list;
    }

    /// <summary>One option, also under the pointer while it is dragged.</summary>
    public static Border ExamChip(QuestionContext context, QuestionGroup group, MatchingContent matching, Option option, bool isPicked)
    {
        var theme = context.Theme!;
        var label = theme.Label(option.ExamTitle(context.Session.ShowsOptionLetters(group)), matching.Headings);
        label.TextWrapping = TextWrapping.Wrap;
        var line = isPicked ? 2 : 1;
        return new Border
        {
            Child = label,
            // The frame takes room inside, so that the chip keeps its size.
            Padding = new Thickness(8 - line, 4 - line, 8 - line, 4 - line),
            BorderThickness = new Thickness(line),
            CornerRadius = new CornerRadius(4),
            Background = theme[color => isPicked ? color.Selected : color.Background],
            BorderBrush = theme[color => isPicked ? color.Accent : color.Chip],
            MaxWidth = 420 * theme.Scale,
        };
    }

    // MARK: Native appearance

    /// <summary>Options that can be used only once fade after use.</summary>
    private static StackPanel Native(QuestionContext context, QuestionGroup group, MatchingContent matching)
    {
        var session = context.Session;
        var list = new StackPanel { Spacing = 6 };
        if (group.Subtitle is { } title) list.Children.Add(new TextBlock { Text = title, FontSize = context.Size, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        foreach (var option in matching.Options)
        {
            var chip = NativeChip(context.Size, option, "ChipStyle");
            AutomationProperties.SetAutomationId(chip, Id(group, option));
            // The menus of the gaps offer the same options to those who don't use a mouse.
            if (!session.IsReview) context.Drag.AddSource(chip, () => new OptionPayload(group.Id, option.Label), () => NativeChip(context.Size, option, "DraggedChipStyle"), () => { });
            context.Follow(name =>
            {
                if (name is null or nameof(ExamSession.Responses)) chip.Opacity = !matching.Reusable && session.ChosenLabels(group).Contains(option.Label) ? 0.45 : 1;
            });
            list.Children.Add(chip);
        }
        if (matching.Reusable) list.Children.Add(new TextBlock { Text = L.T("Options can be used more than once"), Style = Styles.Find("SecondaryTextStyle"), FontSize = 12, TextWrapping = TextWrapping.Wrap });
        return list;
    }

    private static Border NativeChip(double size, Option option, string style)
    {
        var row = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new() { Width = GridLength.Auto, MinWidth = 20 }, new() } };
        row.Children.Add(new TextBlock { Text = option.Label, FontSize = size, FontWeight = FontWeights.SemiBold });
        if (option.Text.Length > 0 && option.Text != option.Label)
        {
            var text = new TextBlock { Text = option.Text, FontSize = size, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
        }
        var chip = new Border { Child = row, Style = Styles.Find(style), Padding = new Thickness(10, 6, 10, 6), MaxWidth = 420 };
        AutomationProperties.SetName(chip, option.FullTitle());
        return chip;
    }
}
