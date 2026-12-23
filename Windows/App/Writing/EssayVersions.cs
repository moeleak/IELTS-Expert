using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Text;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Writing;

/// <summary>The finished essays of a task, the newest first.</summary>
internal sealed partial class EssayVersions : UserControl, IDisposable
{
    private readonly RecordStore store;
    private readonly string unitID;
    private List<Essay>? shown;

    public EssayVersions(RecordStore store, string unitID)
    {
        this.store = store;
        this.unitID = unitID;
        IsTabStop = false;
        store.Changed += OnStoreChanged;
        Show();
    }

    public void Dispose() => store.Changed -= OnStoreChanged;

    private void OnStoreChanged(RecordKinds kinds)
    {
        if (kinds.HasFlag(RecordKinds.Essays)) Show();
    }

    private void Show()
    {
        var essays = store.Essays().Where(essay => essay.UnitID == unitID && essay.IsSubmitted).ToList();
        // The draft is saved all the time, and isn't here.
        if (shown is not null && shown.SequenceEqual(essays)) return;
        shown = essays;
        if (essays.Count == 0)
        {
            Content = new MessageView("\uE8A5", L.T("No Previous Versions"), L.T("Versions are saved here when you click Done."));
            return;
        }
        var list = new ListView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true, Padding = new Thickness(4) };
        AutomationProperties.SetAutomationId(list, "essay-versions");
        AutomationProperties.SetName(list, L.T("Previous Versions"));
        foreach (var essay in essays)
        {
            var date = Labels.ShortDate(essay.SubmittedAt ?? essay.UpdatedAt);
            var details = L.T("%lld words, time used: %@", WordCounter.Count(essay.Text), Clock.Text(essay.Elapsed));
            var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 8, 0, 8), Tag = essay, Children = { new TextBlock { Text = date }, new TextBlock { Text = details, FontSize = 12, TextWrapping = TextWrapping.Wrap, Style = Styles.Find("SecondaryTextStyle") } } };
            var item = new ListViewItem { Content = row };
            AutomationProperties.SetName(item, $"{date}, {details}");
            list.Items.Add(item);
        }
        // The event reports the content of the item.
        list.ItemClick += async (_, args) =>
        {
            if (args.ClickedItem is FrameworkElement { Tag: Essay essay }) await WritingDialogs.ShowEssayAsync(essay, L.T("Previous Versions"), this);
        };
        Content = list;
    }
}
