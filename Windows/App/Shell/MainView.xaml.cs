using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Storage;
using IELTSExpert.History;
using IELTSExpert.Library;
using IELTSExpert.Mistakes;
using IELTSExpert.Mock;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace IELTSExpert.Shell;

/// <summary>A page beside the sidebar.</summary>
internal interface IMainPage
{
    /// <summary>Records or downloads have changed.</summary>
    void Refresh();

    /// <summary>Gives the keyboard to the most useful control.</summary>
    void TakeFocus();
}

public sealed partial class MainView : UserControl
{
    private readonly AppModel model;
    private readonly PracticeContext context;
    private readonly InfoBadge mistakes = new();
    private bool isOutdated;
    /// <summary>The section of the page beside the sidebar.</summary>
    private SidebarSection? shown;

    public MainView(AppModel model, PracticeContext context)
    {
        this.model = model;
        this.context = context;
        InitializeComponent();
        Add(L.T("Practice"), (SidebarSection.Listening, Subject.Listening.Glyph), (SidebarSection.Reading, Subject.Reading.Glyph), (SidebarSection.Writing, Subject.Writing.Glyph));
        Add(L.T("Training"), (SidebarSection.Intensive, "\uE9E9"), (SidebarSection.Spelling, "\uE8AC"), (SidebarSection.Recall, "\uE82D"));
        Add(L.T("Exam"), (SidebarSection.Mock, "\uE916"));
        Add(L.T("Records"), (SidebarSection.History, "\uE81C"), (SidebarSection.Mistakes, "\uEA39"));
        Item(SidebarSection.Mistakes).InfoBadge = mistakes;
        Status.Content = new SidebarStatus(model);
        ShowPane();
        CountMistakes();
        Navigation.SelectedItem = Item(model.Navigator.Section);

        context.Store.Changed += OnRecordsChanged;
        this.Follow(model.Settings, name => { if (name is null or nameof(AppSettings.ShowsSidebar)) ShowPane(); });
        this.Follow(model.Library, name => { if (name is null or nameof(LibraryModel.DownloadedUnits) or nameof(LibraryModel.IsStreaming)) Refresh(); });
        Unloaded += (_, _) => { if (!IsLoaded) context.Store.Changed -= OnRecordsChanged; };
    }

    public LibraryContent Pack => context.Content;

    public bool CanSearch => Page is LibraryPage;

    /// <summary>False while an exercise covers this view.</summary>
    public bool IsInFront
    {
        get;
        set
        {
            var isReturning = value && !field;
            field = value;
            Visibility = Controls.Visible(value);
            if (!isReturning) return;
            if (isOutdated) Refresh();
            DispatcherQueue.TryEnqueue(() => Page?.TakeFocus());
        }
    }

    private IMainPage? Page => Navigation.Content as IMainPage;

    public void Search(string query) => (Page as LibraryPage)?.Search(query);

    private void Add(string header, params ReadOnlySpan<(SidebarSection Section, string Glyph)> sections)
    {
        Navigation.MenuItems.Add(new NavigationViewItemHeader { Content = header });
        foreach (var (section, glyph) in sections)
        {
            var item = new NavigationViewItem { Content = section.Label, Icon = new FontIcon { Glyph = glyph }, Tag = section };
            AutomationProperties.SetAutomationId(item, section.Identifier);
            Navigation.MenuItems.Add(item);
        }
    }

    private NavigationViewItem Item(SidebarSection section) => Navigation.MenuItems.OfType<NavigationViewItem>().First(item => (SidebarSection)item.Tag == section);

    private void ShowSelection(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        // Screen readers select the settings item for a moment, then the view goes back to the section before. Its page has to stay as it is.
        if (args.SelectedItem is not NavigationViewItem { Tag: SidebarSection section } || section == shown) return;
        shown = section;
        Navigation.Content = section switch
        {
            SidebarSection.Mock => new MockPage(model.Navigator, context),
            SidebarSection.History => new HistoryPage(model.Navigator, context),
            SidebarSection.Mistakes => new MistakesPage(model.Navigator, context),
            _ => new LibraryPage(model, context, section),
        };
        model.Navigator.Section = section;
    }

    private void Invoke(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        // The item takes the focus after this event, which would bring this window in front of the settings.
        if (args.InvokedItemContainer == SettingsItem) DispatcherQueue.TryEnqueue(() => App.Current.ShowSettings(model));
    }

    // MARK: Changes

    private void OnRecordsChanged(RecordKinds kinds)
    {
        if (kinds.HasFlag(RecordKinds.Mistakes)) CountMistakes();
        // Answers are saved all the time during an exercise, so the list waits until it is visible.
        if (kinds != RecordKinds.Annotations) Refresh();
    }

    private void Refresh()
    {
        isOutdated = !IsInFront;
        if (IsInFront) Page?.Refresh();
    }

    private void CountMistakes()
    {
        var count = context.Store.OpenMistakeCount();
        mistakes.Value = count;
        mistakes.Visibility = Controls.Visible(count > 0);
    }

    // MARK: Sidebar

    private void ShowPane()
    {
        Navigation.IsPaneOpen = model.Settings.ShowsSidebar;
        OnPaneChanged(Navigation, null);
    }

    private void OnPaneChanged(NavigationView sender, object? args) => Status.Visibility = Controls.Visible(sender.IsPaneOpen);

    /// <summary>In the smallest window, all sections only fit with less room above the headers. The view has to know this before it divides the sidebar.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var margin = new Thickness(0, availableSize.Height < 580 ? -9 : 0, 0, 0);
        foreach (var header in Navigation.MenuItems.OfType<NavigationViewItemHeader>())
        {
            if (header.Margin != margin) header.Margin = margin;
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>
    /// The view limits the height of its items, but forgets to do it again when the area below them changes. After that area became smaller, the items would stand in the middle of the new room.
    /// Without a limit they get all the room that is left.
    /// </summary>
    private void FitItems(object sender, SizeChangedEventArgs args)
    {
        if ((VisualTreeHelper.GetChild(Navigation, 0) as FrameworkElement)?.FindName("MenuItemsScrollViewer") is ScrollViewer items) items.MaxHeight = double.PositiveInfinity;
    }
}
