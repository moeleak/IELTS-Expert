using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Choice = (string Id, string Title, string? TitleZh);

namespace IELTSExpert.Mock;

/// <summary>A button that shows the chosen unit and opens a list to choose another one, with search.</summary>
internal sealed partial class UnitPicker : UserControl
{
    private readonly string name;
    private readonly IReadOnlyList<Choice> choices;
    private readonly Action<string> choose;
    private readonly DropDownButton button = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Flyout flyout = new() { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft };
    private readonly TextBox search = new() { PlaceholderText = L.T("Search"), IsSpellCheckEnabled = false };
    private readonly ListView list = new() { SelectionMode = ListViewSelectionMode.Single, IsItemClickEnabled = true };
    private string selected;

    public UnitPicker(string name, string id, IReadOnlyList<Choice> choices, string selected, Action<string> choose)
    {
        this.name = name;
        this.choices = choices;
        this.selected = selected;
        this.choose = choose;
        IsTabStop = false;
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetAutomationId(search, "unit-search");
        AutomationProperties.SetName(search, L.T("Search"));
        AutomationProperties.SetAutomationId(list, "unit-choices");
        AutomationProperties.SetName(list, name);
        Grid.SetRow(list, 1);
        flyout.Content = new Grid { Width = 380, Height = 420, RowSpacing = 8, RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { search, list } };
        flyout.Opening += (_, _) =>
        {
            search.Text = "";
            ShowChoices();
        };
        flyout.Opened += (_, _) => { if (list.SelectedItem is { } item) list.ScrollIntoView(item, ScrollIntoViewAlignment.Leading); };
        // The list is long, and most of the time nobody looks at it.
        flyout.Closed += (_, _) => list.Items.Clear();
        search.TextChanged += (_, _) => { if (flyout.IsOpen) ShowChoices(); };
        search.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Down) list.Focus(FocusState.Keyboard);
            // Without a search, the first one is any unit.
            else if (args.Key == VirtualKey.Enter && search.Text.Trim().Length > 0 && list.Items is [ListViewItem { Tag: string id }, ..]) Choose(id);
            else return;
            args.Handled = true;
        };
        // The event reports the content of the item.
        list.ItemClick += (_, args) => { if (args.ClickedItem is FrameworkElement { Tag: string id }) Choose(id); };
        button.Flyout = flyout;
        Content = button;
        ShowSelection();
    }

    private void ShowSelection()
    {
        var (_, title, titleZh) = choices.First(choice => choice.Id == selected);
        var english = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis };
        var chinese = new TextBlock { Text = titleZh ?? "", TextTrimming = TextTrimming.CharacterEllipsis, Style = Styles.Find("SecondaryTextStyle") };
        Grid.SetColumn(chinese, 1);
        button.Content = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { english, chinese } };
        AutomationProperties.SetName(button, $"{name}: {title}");
    }

    private void ShowChoices()
    {
        var query = search.Text.Trim();
        list.Items.Clear();
        foreach (var (id, title, titleZh) in choices)
        {
            if (query.Length > 0 && !Search.Contains(title, query) && !Search.Contains(titleZh ?? "", query)) continue;
            var row = new StackPanel { Spacing = 1, Margin = new Thickness(0, 6, 0, 8), Tag = id, Children = { new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap } } };
            if (titleZh is not null) row.Children.Add(new TextBlock { Text = titleZh, FontSize = 12, TextWrapping = TextWrapping.Wrap, Style = Styles.Find("SecondaryTextStyle") });
            var item = new ListViewItem { Content = row, Tag = id };
            AutomationProperties.SetName(item, titleZh is null ? title : $"{title}, {titleZh}");
            AutomationProperties.SetAutomationId(item, $"unit-{id}");
            list.Items.Add(item);
            if (id == selected) list.SelectedItem = item;
        }
    }

    private void Choose(string id)
    {
        selected = id;
        ShowSelection();
        flyout.Hide();
        choose(id);
    }
}
