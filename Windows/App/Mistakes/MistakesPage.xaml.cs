using System.Collections.ObjectModel;
using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Storage;
using IELTSExpert.Shared;
using IELTSExpert.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace IELTSExpert.Mistakes;

/// <summary>The mistakes of one unit, as a group of the list.</summary>
internal sealed partial class MistakeSection(ExamSummary unit, IEnumerable<Mistake> mistakes, Action practise) : ObservableCollection<Mistake>(mistakes)
{
    public ExamSummary Unit => unit;
    public Action Practise => practise;
}

public sealed partial class MistakesPage : UserControl, IMainPage
{
    private readonly Navigator navigator;
    private readonly PracticeContext context;
    private ObservableCollection<MistakeSection> sections = [];

    internal MistakesPage(Navigator navigator, PracticeContext context)
    {
        this.navigator = navigator;
        this.context = context;
        InitializeComponent();
        Heading.Text = SidebarSection.Mistakes.Label;
        AutomationProperties.SetName(List, SidebarSection.Mistakes.Label);
        foreach (var (title, id) in new[] { (L.T("All"), "all"), (Subject.Listening.Label, "listening"), (Subject.Reading.Label, "reading") })
        {
            var item = new SelectorBarItem { Text = title };
            AutomationProperties.SetAutomationId(item, $"mistakes-{id}");
            Subjects.Items.Add(item);
        }
        Subjects.SelectedItem = Subjects.Items[0];
        List.HandleRows(row => Open((Mistake)row), row => Menu((Mistake)row));
        Refresh();
    }

    public void Refresh()
    {
        var subject = Subjects.Items.IndexOf(Subjects.SelectedItem) switch { 1 => Subject.Listening, 2 => Subject.Reading, _ => (Subject?)null };
        var groups = MistakeGroup.Read(context.Content, context.Store, subject, Mastered.IsChecked == true);
        List<MistakeSection> rows = [.. groups.Select(group => new MistakeSection(group.Unit, group.Mistakes, () => navigator.Open(new Activity.Practice(group.Unit.Id))))];
        var selected = (List.SelectedItem as Mistake)?.Id;
        // Few changes are made one by one, so that the list keeps its place.
        if (List.ItemsSource is null || !RowUpdate.TryApply(sections, rows, section => section.Unit.Id, (_, _) => true) || !UpdateRows(rows))
        {
            sections = [.. rows];
            List.ItemsSource = new CollectionViewSource { IsSourceGrouped = true, Source = sections }.View;
        }
        // A list with groups chooses the first row by itself.
        List.SelectedItem = selected is null ? null : sections.SelectMany(section => section).FirstOrDefault(mistake => mistake.Id == selected);
        Amount.Text = L.T("%lld questions", rows.Sum(section => section.Count));
        Empty.Content = rows.Count > 0 ? null : new MessageView("\uE930", L.T("No Mistakes"), L.T("Questions you get wrong are collected here when you submit. Answer one correctly later and it is marked as mastered."));
    }

    public void TakeFocus() => List.FocusRows();

    private bool UpdateRows(List<MistakeSection> rows) => sections.Zip(rows).All(pair => RowUpdate.TryApply(pair.First, pair.Second, mistake => mistake.Id, (a, b) => a == b));

    private void ShowRow(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not Mistake mistake) return;
        ((MistakeRowView)args.ItemContainer.ContentTemplateRoot).Show(mistake, () => Open(mistake));
        AutomationProperties.SetName(args.ItemContainer, MistakeRowView.Describe(mistake));
        AutomationProperties.SetAutomationId(args.ItemContainer, $"mistake-{mistake.UnitID}-{mistake.Number}");
        args.Handled = true;
    }

    private void OnSubjectChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (List.ItemsSource is not null) Refresh();
    }

    private void OnMasteredChanged(object sender, RoutedEventArgs args) => Refresh();

    private MenuFlyout Menu(Mistake mistake) => new()
    {
        Items =
        {
            Controls.MenuItem(L.T("Explanations"), () => Open(mistake), "menu-open"),
            Controls.MenuItem(mistake.IsMastered ? L.T("Mark as Not Mastered") : L.T("Mark as Mastered"), () => context.Store.SetMastered(mistake.Id, !mistake.IsMastered), "menu-mastered"),
        },
    };

    private void Open(Mistake mistake) => navigator.Open(new Activity.Mistake(mistake.UnitID, mistake.Number, mistake.LastResponse));
}
