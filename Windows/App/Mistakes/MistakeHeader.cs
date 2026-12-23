using IELTSExpert.Core.Localization;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Mistakes;

/// <summary>The unit above its mistakes, with a way to practise it again.</summary>
public sealed partial class MistakeHeader : UserControl
{
    private readonly TextBlock title = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock chinese = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Style = Styles.Find("SecondaryTextStyle") };
    private readonly HyperlinkButton practise = new() { Content = L.T("Practise Again"), Padding = new Thickness(8, 4, 8, 5), VerticalAlignment = VerticalAlignment.Center };
    private MistakeSection? section;

    public MistakeHeader()
    {
        IsTabStop = false;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        practise.Click += (_, _) => section?.Practise();
        Grid.SetColumn(chinese, 1);
        Grid.SetColumn(practise, 2);
        Content = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } },
            Children = { title, chinese, practise },
        };
        // The list hands over the group when it uses the header.
        DataContextChanged += (_, args) => Show(args.NewValue as MistakeSection);
    }

    private void Show(MistakeSection? shown)
    {
        section = shown;
        if (shown is null) return;
        title.Text = shown.Unit.Title;
        chinese.Text = shown.Unit.TitleZh ?? "";
        AutomationProperties.SetName(practise, $"{L.T("Practise Again")}, {shown.Unit.Title}");
        AutomationProperties.SetAutomationId(practise, $"practise-again-{shown.Unit.Id}");
    }
}
