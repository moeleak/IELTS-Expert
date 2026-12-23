using System.ComponentModel;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Settings;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Recall;

/// <summary>Hides one language to recall it from the other.</summary>
internal enum Cover
{
    None,
    English,
    Chinese,
}

/// <summary>Sentences and summaries of recent exams, in both languages.</summary>
internal sealed partial class RecallScreen : UserControl, IDisposable
{
    private readonly AppSettings settings;
    private readonly StackPanel column = new() { Spacing = 24, Padding = new Thickness(24), MaxWidth = 820 };
    private readonly List<(Cover Language, RecallLine Line)> lines = [];
    private readonly List<TextBlock> titles = [];

    public RecallScreen(RecallDocument document, AppSettings settings, Action close)
    {
        this.settings = settings;
        IsTabStop = false;
        var covers = new SelectorBar();
        AutomationProperties.SetName(covers, L.T("Show"));
        foreach (var cover in Enum.GetValues<Cover>())
        {
            var item = new SelectorBarItem { Text = cover switch { Cover.English => L.T("Hide English"), Cover.Chinese => L.T("Hide Chinese"), _ => L.T("English and Chinese") } };
            AutomationProperties.SetAutomationId(item, $"cover-{cover}");
            covers.Items.Add(item);
        }
        covers.SelectedItem = covers.Items[0];
        covers.SelectionChanged += (_, _) => { if (covers.SelectedItem is { } item) Hide((Cover)covers.Items.IndexOf(item)); };
        var header = new ScreenHeader(document.Title, close) { Subtitle = document.TitleZh ?? L.T("Recall") };
        header.Show(covers, new TextSizeButton(settings));

        foreach (var section in document.Sections) column.Children.Add(Section(section));
        var page = new Grid { Style = Styles.Find("PaneStyle"), Children = { Scrolling.Page(column, "recall", document.Title, isText: true) } };
        Grid.SetRow(page, 1);
        Content = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { header, page } };
        ShowSize();
        settings.PropertyChanged += OnSettingsChanged;
        Shortcuts.AddTextSizes(this, offset => { if (!Dialogs.IsOpen(XamlRoot)) settings.StepTextSize(offset); });
    }

    public void Dispose() => settings.PropertyChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AppSettings.TextSize)) ShowSize();
    }

    private void ShowSize()
    {
        foreach (var title in titles) title.FontSize = settings.TextSize + 4;
        foreach (var (_, line) in lines) line.TextSize = settings.TextSize;
    }

    /// <summary>Another choice hides everything again that was revealed.</summary>
    private void Hide(Cover cover)
    {
        foreach (var (language, line) in lines) line.IsCovered = language == cover;
    }

    private StackPanel Section(RecallSection section)
    {
        var view = new StackPanel { Spacing = 10 };
        if (section.Title is { } title)
        {
            var heading = new TextBlock { Text = title, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            titles.Add(heading);
            view.Children.Add(heading);
        }
        foreach (var entry in section.Entries)
        {
            var texts = new StackPanel { Spacing = 4 };
            foreach (var (language, text) in new[] { (Cover.English, entry.English), (Cover.Chinese, entry.Chinese) })
            {
                if (text is null) continue;
                var line = new RecallLine(text, isSecondary: language == Cover.Chinese);
                lines.Add((language, line));
                texts.Children.Add(line);
            }
            view.Children.Add(new Border { Child = texts, Style = Styles.Find("ChipStyle"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12) });
        }
        return view;
    }
}

/// <summary>A text that can be covered. The cover has the size of the text, so nothing moves when it goes away.</summary>
internal sealed partial class RecallLine : UserControl
{
    private readonly TextBlock text;
    private readonly Grid grid;
    private Button? cover;

    public RecallLine(string content, bool isSecondary)
    {
        IsTabStop = false;
        text = new TextBlock { Text = content, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, HorizontalAlignment = HorizontalAlignment.Left };
        if (isSecondary) text.Style = Styles.Find("SecondaryTextStyle");
        Content = grid = new Grid { Children = { text } };
    }

    public double TextSize { set => text.FontSize = value; }

    public bool IsCovered
    {
        set
        {
            if (value == cover is not null) return;
            text.Opacity = value ? 0 : 1;
            // Neither the pointer nor assistive apps find what is hidden.
            text.IsHitTestVisible = !value;
            AutomationProperties.SetAccessibilityView(text, value ? AccessibilityView.Raw : AccessibilityView.Content);
            if (cover is not null)
            {
                // Otherwise the next cover would get it, and nobody would hear the text.
                if (cover.FocusState != FocusState.Unfocused) text.Focus(FocusState.Programmatic);
                grid.Children.Remove(cover);
                cover = null;
                return;
            }
            var hint = new TextBlock { Text = L.T("Click to reveal"), FontSize = 12, Style = Styles.Find("SecondaryTextStyle") };
            cover = new Button { Content = hint, Style = Styles.Find("RecallCoverStyle"), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            cover.Click += (_, _) => IsCovered = false;
            AutomationProperties.SetName(cover, L.T("Hidden. Click to reveal."));
            AutomationProperties.SetAutomationId(cover, "reveal");
            grid.Children.Add(cover);
        }
    }
}
