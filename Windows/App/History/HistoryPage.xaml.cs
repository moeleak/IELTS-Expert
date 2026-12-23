using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using IELTSExpert.Shell;
using IELTSExpert.Writing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace IELTSExpert.History;

public sealed partial class HistoryPage : UserControl, IMainPage
{
    private readonly Navigator navigator;
    private readonly PracticeContext context;

    internal HistoryPage(Navigator navigator, PracticeContext context)
    {
        this.navigator = navigator;
        this.context = context;
        InitializeComponent();
        OpenButton.MakeProminent();
        Heading.Text = SidebarSection.History.Label;
        AutomationProperties.SetName(List, SidebarSection.History.Label);
        foreach (var column in HistoryRowView.CreateColumns()) Header.ColumnDefinitions.Add(column);
        foreach (var (index, title) in new[] { L.T("Date"), L.T("Exercise"), L.T("Type"), L.T("Score"), L.T("Band"), L.T("Time") }.Index())
        {
            var label = new TextBlock { Text = title, Style = Styles.Find("CaptionTextBlockStyle"), TextWrapping = TextWrapping.NoWrap };
            Grid.SetColumn(label, index);
            Header.Children.Add(label);
        }
        List.HandleRows(row => Open((HistoryRow)row), row => Menu((HistoryRow)row));
        List.KeyDown += (_, args) =>
        {
            if (args.Key != VirtualKey.Delete || Selected is not { } row) return;
            args.Handled = true;
            DeleteAsync(row);
        };
        Refresh();
    }

    private HistoryRow? Selected => List.SelectedItem as HistoryRow;

    public void Refresh()
    {
        var rows = HistoryRow.Read(context.Content, context.Store);
        List.ShowRows(rows, row => row.Id, HistoryRowView.AreEqual);
        Header.Visibility = Controls.Visible(rows.Count > 0);
        Empty.Content = rows.Count > 0 ? null : new MessageView("\uE81C", L.T("No Records Yet"), L.T("Practices and mock exams appear here once you start them."));
    }

    public void TakeFocus() => List.FocusRows();

    private void ShowRow(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not HistoryRow row) return;
        ((HistoryRowView)args.ItemContainer.ContentTemplateRoot).Show(row);
        AutomationProperties.SetName(args.ItemContainer, HistoryRowView.Describe(row));
        args.Handled = true;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args) => OpenButton.IsEnabled = DeleteButton.IsEnabled = Selected is not null;

    // MARK: Actions

    private MenuFlyout Menu(HistoryRow row) => new()
    {
        Items = { Controls.MenuItem(L.T("Open"), () => Open(row), "menu-open"), new MenuFlyoutSeparator(), Controls.MenuItem(L.T("Delete…"), () => DeleteAsync(row), "menu-delete") },
    };

    private void OpenSelected(object sender, RoutedEventArgs args) => Open(Selected);

    private void DeleteSelected(object sender, RoutedEventArgs args) => DeleteAsync(Selected);

    private async void Open(HistoryRow? row)
    {
        if (row?.Attempt is { } attempt) navigator.Open(new Activity.Resume(attempt.Id));
        // A draft goes on where it was left. A mock exam can't, not even after a crash.
        else if (row?.Essay is { IsSubmitted: false, IsMock: false } draft) navigator.Open(new Activity.Writing(draft.UnitID));
        else if (row?.Essay is { } essay) await WritingDialogs.ShowEssayAsync(essay, row.Title, this);
    }

    private async void DeleteAsync(HistoryRow? row)
    {
        if (row is null || !await Dialogs.ConfirmAsync(this, L.T("Delete this record?"), L.T("This can’t be undone. Your mistakes are not affected."), L.T("Delete"))) return;
        if (row.Attempt is { } attempt) context.Store.DeleteAttempt(attempt.Id);
        else if (row.Essay is { } essay) context.Store.DeleteEssays([essay.Id]);
        List.FocusRows();
    }
}
