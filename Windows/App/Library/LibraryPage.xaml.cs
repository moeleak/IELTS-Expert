using System.Collections.ObjectModel;
using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using IELTSExpert.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace IELTSExpert.Library;

public sealed partial class LibraryPage : UserControl, IMainPage
{
    private readonly AppModel model;
    private readonly PracticeContext context;
    private readonly SidebarSection section;
    private readonly List<(LibraryColumn Column, FontIcon Arrow)> arrows = [];

    /// <summary>All rows of the section, and those that match the filters in the chosen order.</summary>
    private IReadOnlyList<LibraryRow> all = [];
    private ObservableCollection<LibraryRow> shown = [];
    private LibraryFilter filter = new();
    private LibraryOrder order = new();

    internal LibraryPage(AppModel model, PracticeContext context, SidebarSection section)
    {
        this.model = model;
        this.context = context;
        this.section = section;
        InitializeComponent();
        Heading.Text = section.Label;
        AutomationProperties.SetName(List, section.Label);
        foreach (var column in LibraryRowView.CreateColumns()) Header.ColumnDefinitions.Add(column);
        AddHeader(LibraryColumn.Title, L.T("Title"));
        AddHeader(LibraryColumn.Part, section.PartTitle);
        AddHeader(LibraryColumn.Kind, KindTitle);
        AddHeader(LibraryColumn.Accuracy, L.T("Average Accuracy"));
        AddHeader(LibraryColumn.Status, L.T("Status"));
        var downloaded = new TextBlock { Text = L.T("Downloaded"), Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
        Grid.SetColumn(downloaded, Header.ColumnDefinitions.Count - 1);
        Header.Children.Add(downloaded);
        FilterMenu.Opening += (_, _) => FillFilterMenu();
        // The list handles Enter by itself, but does nothing with it.
        List.AddHandler(KeyDownEvent, new KeyEventHandler(OpenWithEnter), true);
        Refresh();
    }

    private string KindTitle => section == SidebarSection.Writing ? L.T("Category") : L.T("Question Type");

    private bool ShowsDownloads => model.Library.IsStreaming && section.UsesExams;

    private LibraryRow? Selected => List.SelectedItem as LibraryRow;

    // MARK: Rows

    public void Refresh()
    {
        all = LibraryRows.Read(section, context.Content, context.Store, model.Library.DownloadedUnits);
        LibraryRowView.ShowDownloads(Header.ColumnDefinitions, ShowsDownloads);
        MisspelledButton.Visibility = Controls.Visible(section == SidebarSection.Spelling && context.Store.Spelling().Any(record => !record.IsMastered));
        Update();
    }

    public void Search(string query)
    {
        filter = filter with { Query = query.Trim() };
        Update();
    }

    public void TakeFocus()
    {
        if (Selected is { } row && List.ContainerFromItem(row) is Control container) container.Focus(FocusState.Programmatic);
        else List.Focus(FocusState.Programmatic);
    }

    private void Update()
    {
        List<LibraryRow> rows = [.. all.Where(filter.Includes).Order(order)];
        if (rows.Select(row => row.Id).SequenceEqual(shown.Select(row => row.Id)))
        {
            // Replacing only what has changed keeps the place in the list.
            var selected = List.SelectedIndex;
            for (var index = 0; index < rows.Count; index++)
            {
                if (!LibraryRowView.AreEqual(rows[index], shown[index])) shown[index] = rows[index];
            }
            List.SelectedIndex = selected;
        }
        else
        {
            var selected = Selected?.Id;
            shown = [.. rows];
            List.ItemsSource = shown;
            List.SelectedItem = shown.FirstOrDefault(row => row.Id == selected);
            if (List.SelectedItem is { } item) List.ScrollIntoView(item);
        }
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
        ((LibraryRowView)args.ItemContainer.ContentTemplateRoot).Show(row, ShowsDownloads);
        AutomationProperties.SetAutomationId(args.ItemContainer, $"unit-{row.Id}");
        AutomationProperties.SetName(args.ItemContainer, LibraryRowView.Describe(row, section.PartTitle));
        args.Handled = true;
    }

    // MARK: Header

    private void AddHeader(LibraryColumn column, string title)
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

    private void FillFilterMenu()
    {
        FilterMenu.Items.Clear();
        var albums = context.Content.Catalog.Albums.Where(album => album.Subject == section.Subject).ToList();
        if ((section.UsesExams || section == SidebarSection.Writing) && albums.Count > 1) AddChoices(L.T("Collection"), albums.Select(album => (album.Title, (string?)album.Id)), filter.Album, album => filter with { Album = album });
        AddChoices(
            section.PartTitle,
            all.Select(row => row.Part).Distinct().Order().Select(part => (part == 0 ? L.T("Unspecified") : $"{section.PartTitle} {part}", (int?)part)),
            filter.Part,
            part => filter with { Part = part });
        AddChoices(KindTitle, all.SelectMany(row => row.Kinds).Distinct().Order(Comparer<string>.Create(Core.Library.Search.Compare)).Select(kind => (kind, (string?)kind)), filter.Kind, kind => filter with { Kind = kind });
        AddChoices(L.T("Status"), Enum.GetValues<RowStatus>().Select(status => (LibraryRow.StatusLabel(status), (RowStatus?)status)), filter.Status, status => filter with { Status = status });
        FilterMenu.Items.Add(new MenuFlyoutSeparator());
        var clear = Controls.MenuItem(L.T("Clear Filters"), () => Filter(filter.Cleared()), "clear-filters");
        clear.IsEnabled = filter.IsActive;
#if PREVIEW
        Trace(clear);
#endif
        FilterMenu.Items.Add(clear);
    }

#if PREVIEW
    /// <summary>Lets the UI tests see which events a menu item gets.</summary>
    private void Trace(MenuFlyoutItem item)
    {
        var start = Environment.TickCount64;
        var events = "";
        void Add(string name) => AutomationProperties.SetHelpText(Amount, events += $"{name} {Environment.TickCount64 - start}; ");
        item.AddHandler(PointerEnteredEvent, new PointerEventHandler((_, _) => Add("entered")), true);
        item.AddHandler(PointerExitedEvent, new PointerEventHandler((_, _) => Add("exited")), true);
        item.AddHandler(PointerPressedEvent, new PointerEventHandler((_, args) => Add($"pressed handled={args.Handled}")), true);
        item.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, args) => Add($"released handled={args.Handled}")), true);
        item.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => Add("capture lost")), true);
        item.AddHandler(PointerCanceledEvent, new PointerEventHandler((_, _) => Add("canceled")), true);
        item.GotFocus += (_, _) => Add("focus");
        item.LostFocus += (_, _) => Add("focus lost");
        item.Click += (_, _) => Add("click");
        FilterMenu.Closed += (_, _) => Add("closed");
    }
#endif

    private void AddChoices<T>(string title, IEnumerable<(string Title, T Value)> choices, T chosen, Func<T, LibraryFilter> change)
    {
        var menu = new MenuFlyoutSubItem { Text = title };
        foreach (var (name, value) in choices.Prepend((L.T("All"), default!)))
        {
            var item = new RadioMenuFlyoutItem { Text = name, GroupName = title, IsChecked = EqualityComparer<T>.Default.Equals(value, chosen) };
            item.Click += (_, _) => Filter(change(value));
            menu.Items.Add(item);
        }
        FilterMenu.Items.Add(menu);
    }

    // MARK: Opening

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args) => StartButton.IsEnabled = Selected is not null;

    private void Start(object sender, RoutedEventArgs args) => Open(Selected);

    private void PractiseMisspelled(object sender, RoutedEventArgs args) => model.Navigator.Open(new Activity.SpellingMistakes());

    private void OpenTapped(object sender, DoubleTappedRoutedEventArgs args) => Open(RowAt(args.OriginalSource));

    private void OpenWithEnter(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Enter && RowAt(args.OriginalSource) is { } row) Open(row);
    }

    private void Open(LibraryRow? row)
    {
        if (row is not null) model.Navigator.Open(Activity.ForUnit(row.Id, section));
    }

    private LibraryRow? RowAt(object source)
    {
        for (var element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is ListViewItem item) return List.ItemFromContainer(item) as LibraryRow;
        }
        return null;
    }

    private void ShowMenu(UIElement sender, ContextRequestedEventArgs args)
    {
        if (RowAt(args.OriginalSource) is not { } row) return;
        args.Handled = true;
        List.SelectedItem = row;
        var menu = new MenuFlyout { Items = { Controls.MenuItem(L.T("Open"), () => Open(row), "menu-open") } };
        if (section == SidebarSection.Listening) menu.Items.Add(Controls.MenuItem(L.T("Intensive Listening"), () => model.Navigator.Open(new Activity.Intensive(row.Id)), "menu-intensive"));
        if (section == SidebarSection.Intensive) menu.Items.Add(Controls.MenuItem(L.T("Practise"), () => model.Navigator.Open(new Activity.Practice(row.Id)), "menu-practise"));
        if (args.TryGetPosition(List, out var position)) menu.ShowAt(List, position);
        else menu.ShowAt((FrameworkElement)List.ContainerFromItem(row));
    }
}
