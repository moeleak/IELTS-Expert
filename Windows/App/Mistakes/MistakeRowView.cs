using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Storage;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Mistakes;

/// <summary>One question that was answered wrong.</summary>
public sealed partial class MistakeRowView : UserControl
{
    private readonly TextBlock number = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock response = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Style = Styles.Find("SecondaryTextStyle") };
    private readonly TextBlock mastered = new() { Text = $"✓ {L.T("Mastered")}", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Style = Styles.Find("CorrectTextStyle") };
    private readonly TextBlock count = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Style = Styles.Find("CautionTextStyle") };
    private readonly Button explain = new() { Content = new FontIcon { Glyph = "\uE76C", FontSize = 12 }, Style = Styles.Find("SubtleButtonStyle"), Padding = new Thickness(8), VerticalAlignment = VerticalAlignment.Center, IsTabStop = false };
    private Action? open;

    public MistakeRowView()
    {
        IsTabStop = false;
        // The row does the same with Enter.
        AutomationProperties.SetName(explain, L.T("Explanations"));
        AutomationProperties.SetAutomationId(explain, "explain");
        ToolTipService.SetToolTip(explain, L.T("Explanations"));
        explain.Click += (_, _) => open?.Invoke();
        FrameworkElement[] parts = [number, response, mastered, count, explain];
        var row = new Grid { MinHeight = 44, ColumnSpacing = 12 };
        foreach (var (index, part) in parts.Index())
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = index == 0 ? new GridLength(96) : index == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetColumn(part, index);
            row.Children.Add(part);
        }
        Content = row;
    }

    private static string Number(Mistake mistake) => L.T("Question %lld", mistake.Number);

    private static string Response(Mistake mistake) => mistake.LastResponse.Length == 0 ? L.T("Not answered") : L.T("Your answer: %@", mistake.LastResponse);

    private static string Count(Mistake mistake) => mistake.WrongCount > 1 ? L.T("Wrong %lld times", mistake.WrongCount) : "";

    /// <summary>Everything that the row shows, for assistive technologies.</summary>
    internal static string Describe(Mistake mistake)
    {
        IEnumerable<string> parts = [Number(mistake), Response(mistake), mistake.IsMastered ? L.T("Mastered") : "", Count(mistake)];
        return string.Join(", ", parts.Where(part => part.Length > 0));
    }

    internal void Show(Mistake mistake, Action opened)
    {
        open = opened;
        number.Text = Number(mistake);
        response.Text = Response(mistake);
        mastered.Visibility = Controls.Visible(mistake.IsMastered);
        count.Text = Count(mistake);
        count.Visibility = Controls.Visible(mistake.WrongCount > 1);
    }
}
