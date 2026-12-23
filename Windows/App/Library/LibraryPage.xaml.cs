using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using IELTSExpert.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Library;

public sealed partial class LibraryPage : UserControl, IMainPage
{
    private readonly AppModel model;
    private readonly PracticeContext context;
    private readonly SidebarSection section;
    private readonly List<(LibraryColumn Column, FontIcon Arrow)> arrows = [];

    /// <summary>All rows of the section, also those that the filters hide.</summary>
    private IReadOnlyList<LibraryRow> all = [];
    private LibraryFilter filter = new();
    private LibraryOrder order = new();
    private readonly Button accuracy;
    private readonly TextBlock downloaded;
    private OptionalColumns? columns;

    internal LibraryPage(AppModel model, PracticeContext context, SidebarSection section)
    {
        this.model = model;
        this.context = context;
        this.section = section;
        InitializeComponent();
        StartButton.MakeProminent();
        Heading.Text = section.Label;
        AutomationProperties.SetName(List, section.Label);
        foreach (var column in LibraryRowView.CreateColumns()) Header.ColumnDefinitions.Add(column);
        AddHeader(LibraryColumn.Title, L.T("Title"));
        AddHeader(LibraryColumn.Part, section.PartTitle);
        AddHeader(LibraryColumn.Kind, KindTitle);
        accuracy = AddHeader(LibraryColumn.Accuracy, L.T("Average Accuracy"));
        AddHeader(LibraryColumn.Status, L.T("Status"));
        downloaded = new TextBlock { Text = L.T("Downloaded"), Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
        Grid.SetColumn(downloaded, Header.ColumnDefinitions.Count - 1);
        Header.Children.Add(downloaded);
        PrepareFilterMenu();
        List.HandleRows(row => Open((LibraryRow)row), row => Menu((LibraryRow)row));
        Header.SizeChanged += (_, _) => ShowColumns();
        Refresh();
    }

    private string KindTitle => section == SidebarSection.Writing ? L.T("Category") : L.T("Question Type");

    private LibraryRow? Selected => List.SelectedItem as LibraryRow;

    // MARK: Rows

    public void Refresh()
    {
        all = LibraryRows.Read(section, context.Content, context.Store, model.Library.DownloadedUnits);
        ShowColumns();
        MisspelledButton.Visibility = Controls.Visible(section == SidebarSection.Spelling && context.Store.Spelling().Any(record => !record.IsMastered));
        Update();
    }

    public void Search(string query)
    {
        filter = filter with { Query = query.Trim() };
        Update();
    }

    public void TakeFocus() => List.FocusRows();

    private void Update()
    {
        List<LibraryRow> rows = [.. all.Where(filter.Includes).Order(order)];
        List.ShowRows(rows, row => row.Id, LibraryRowView.AreEqual);
        Amount.Text = rows.Count == all.Count ? L.T("%lld sets", all.Count) : L.T("%lld of %lld sets", rows.Count, all.Count);
        FilterIcon.Visibility = Controls.Visible(!filter.IsActive);
        ActiveFilterIcon.Visibility = Controls.Visible(filter.IsActive);
        ShowEmpty(rows.Count == 0);
    }

    private void ShowEmpty(bool isEmpty) => Empty.Content = !isEmpty ? null
        : filter.IsActive ? new MessageView("\uE71C", L.T("No Matching Exercises"), "", Controls.Button(L.T("Clear Filters"), () => Filter(filter.Cleared())))
        : new MessageView("\uE721", L.T("No Results for “%@”", filter.Query), L.T("Check the spelling or try other words."));

    private void ShowRow(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not LibraryRow row) return;
        ((LibraryRowView)args.ItemContainer.ContentTemplateRoot).Show(row, columns.GetValueOrDefault());
        AutomationProperties.SetAutomationId(args.ItemContainer, $"unit-{row.Id}");
        AutomationProperties.SetName(args.ItemContainer, LibraryRowView.Describe(row, section.PartTitle));
        args.Handled = true;
    }

    // MARK: Header

    private void ShowColumns()
    {
        var changed = OptionalColumns.For(Header.ActualWidth - Header.Padding.Left - Header.Padding.Right, model.Library.IsStreaming && section.UsesExams);
        if (changed == columns) return;
        columns = changed;
        changed.Show(Header.ColumnDefinitions);
        accuracy.Visibility = Controls.Visible(changed.Accuracy);
        downloaded.Visibility = Controls.Visible(changed.Downloads);
        // The list only updates rows with other contents.
        foreach (var row in List.Items.OfType<LibraryRow>())
        {
            if (List.ContainerFromItem(row) is ListViewItem { ContentTemplateRoot: LibraryRowView view }) view.Show(row, changed);
        }
    }

    private Button AddHeader(LibraryColumn column, string title)
    {
        var arrow = new FontIcon { FontSize = 10 };
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = title, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], TextWrapping = TextWrapping.NoWrap }, arrow } },
            Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
            Padding = new Thickness(8, 4, 8, 4),
            // The text of the header lines up with the text of the rows.
            Margin = new Thickness(-8, 0, 0, 4),
        };
        AutomationProperties.SetName(button, title);
        AutomationProperties.SetAutomationId(button, $"sort-{column.ToString().ToLowerInvariant()}");
        button.Click += (_, _) =>
        {
            order = order.Clicked(column);
            ShowOrder();
            Update();
        };
        Grid.SetColumn(button, (int)column);
        Header.Children.Add(button);
        arrows.Add((column, arrow));
        ShowOrder();
        return button;
    }

    private void ShowOrder()
    {
        foreach (var (column, arrow) in arrows)
        {
            arrow.Glyph = order.IsDescending ? "\uE70D" : "\uE70E";
            arrow.Visibility = Controls.Visible(column == order.Column);
        }
    }

    // MARK: Filters

    private void Filter(LibraryFilter changed)
    {
        filter = changed;
        Update();
    }

    /// <summary>Every opening gets a menu of its own. With other items in the same menu, WinUI ignores the first click after a submenu was used.</summary>
    private void PrepareFilterMenu()
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        menu.Opening += (_, _) => Fill(menu);
        menu.Closed += (_, _) => PrepareFilterMenu();
        FilterButton.Flyout = menu;
    }

    private void Fill(MenuFlyout menu)
    {
        var albums = context.Content.Catalog.Albums.Where(album => album.Subject == section.Subject).ToList();
        if ((section.UsesExams || section == SidebarSection.Writing) && albums.Count > 1) AddChoices(menu, L.T("Collection"), albums.Select(album => (album.Title, (string?)album.Id)), filter.Album, album => filter with { Album = album });
        AddChoices(
            menu,
            section.PartTitle,
            all.Select(row => row.Part).Distinct().Order().Select(part => (part == 0 ? L.T("Unspecified") : $"{section.PartTitle} {part}", (int?)part)),
            filter.Part,
            part => filter with { Part = part });
        AddChoices(menu, KindTitle, all.SelectMany(row => row.Kinds).Distinct().Order(Comparer<string>.Create(Core.Library.Search.Compare)).Select(kind => (kind, (string?)kind)), filter.Kind, kind => filter with { Kind = kind });
        AddChoices(menu, L.T("Status"), Enum.GetValues<RowStatus>().Select(status => (LibraryRow.StatusLabel(status), (RowStatus?)status)), filter.Status, status => filter with { Status = status });
        menu.Items.Add(new MenuFlyoutSeparator());
        var clear = Controls.MenuItem(L.T("Clear Filters"), () => Filter(filter.Cleared()), "clear-filters");
        clear.IsEnabled = filter.IsActive;
        menu.Items.Add(clear);
    }

    private void AddChoices<T>(MenuFlyout menu, string title, IEnumerable<(string Title, T Value)> choices, T chosen, Func<T, LibraryFilter> change)
    {
        var submenu = new MenuFlyoutSubItem { Text = title };
        foreach (var (name, value) in choices.Prepend((L.T("All"), default!)))
        {
            var item = new RadioMenuFlyoutItem { Text = name, GroupName = title, IsChecked = EqualityComparer<T>.Default.Equals(value, chosen) };
            item.Click += (_, _) => Filter(change(value));
            submenu.Items.Add(item);
        }
        menu.Items.Add(submenu);
    }

    // MARK: Opening

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args) => StartButton.IsEnabled = Selected is not null;

    private void Start(object sender, RoutedEventArgs args) => Open(Selected);

    private void PractiseMisspelled(object sender, RoutedEventArgs args) => model.Navigator.Open(new Activity.SpellingMistakes());

    private void Open(LibraryRow? row)
    {
        if (row is not null) model.Navigator.Open(Activity.ForUnit(row.Id, section));
    }

    private MenuFlyout Menu(LibraryRow row)
    {
        var menu = new MenuFlyout { Items = { Controls.MenuItem(L.T("Open"), () => Open(row), "menu-open") } };
        if (section == SidebarSection.Listening) menu.Items.Add(Controls.MenuItem(L.T("Intensive Listening"), () => model.Navigator.Open(new Activity.Intensive(row.Id)), "menu-intensive"));
        if (section == SidebarSection.Intensive) menu.Items.Add(Controls.MenuItem(L.T("Practise"), () => model.Navigator.Open(new Activity.Exercise(row.Id)), "menu-practise"));
        return menu;
    }
}
