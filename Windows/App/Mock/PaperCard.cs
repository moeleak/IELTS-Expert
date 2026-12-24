using IELTSExpert.Core;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Mock;

/// <summary>The paper of one subject.</summary>
internal sealed partial class PaperCard : UserControl
{
    private readonly Subject subject;
    private readonly Func<int, IReadOnlyList<PaperChoice>> choices;
    private readonly StackPanel parts = new() { Spacing = 8 };
    private readonly Button shuffle, start;
    private string[]? paper;

    /// <param name="choices">The units for a part, which counts from 1.</param>
    /// <param name="draw">Puts another paper together.</param>
    public PaperCard(Subject subject, string summary, Func<int, IReadOnlyList<PaperChoice>> choices, Action draw, Action begin)
    {
        this.subject = subject;
        this.choices = choices;
        IsTabStop = false;
        var name = subject.ToString().ToLowerInvariant();
        shuffle = Controls.Button(L.T("Shuffle"), draw, id: $"shuffle-{name}");
        shuffle.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new FontIcon { Glyph = "\uE8B1", FontSize = 14 }, new TextBlock { Text = L.T("Shuffle") } } };
        start = Controls.Button(L.T("Start"), begin, isProminent: true, id: $"start-{name}");
        // There are three of each on the page.
        AutomationProperties.SetName(shuffle, $"{L.T("Shuffle")}, {subject.Label()}");
        AutomationProperties.SetName(start, $"{L.T("Start")}, {subject.Label()}");

        var title = new TextBlock { Text = subject.Label(), FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { new FontIcon { Glyph = subject.Glyph, FontSize = 20 }, title } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { shuffle, start } };
        Grid.SetColumn(buttons, 1);
        Content = new Border
        {
            Style = Styles.Find("CardStyle"),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { heading, buttons } },
                    new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap, Style = Styles.Find("SecondaryTextStyle") },
                    parts,
                },
            },
        };
    }

    /// <summary>The units of the paper. Null when it was used, or when the pack has too few of them.</summary>
    public IReadOnlyList<string>? Paper
    {
        get => paper;
        set
        {
            paper = value is null ? null : [.. value];
            start.IsEnabled = shuffle.IsEnabled = value is not null;
            parts.Children.Clear();
            if (value is null) parts.Children.Add(new TextBlock { Text = L.T("This question pack is missing some parts needed for a full paper."), TextWrapping = TextWrapping.Wrap, Style = Styles.Find("SecondaryTextStyle") });
            else foreach (var (index, id) in value.Index()) parts.Children.Add(Part(index, id));
        }
    }

    public void TakeFocus() => start.Focus(FocusState.Programmatic);

    private Grid Part(int index, string id)
    {
        var name = $"{subject.PartName()} {index + 1}";
        var picker = new UnitPicker(name, $"choose-{subject.ToString().ToLowerInvariant()}-{index + 1}", choices(index + 1), id, chosen => { if (paper is not null) paper[index] = chosen; });
        Grid.SetColumn(picker, 1);
        return new Grid { ColumnDefinitions = { new() { Width = new GridLength(88) }, new() }, Children = { new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Style = Styles.Find("SecondaryTextStyle") }, picker } };
    }
}
