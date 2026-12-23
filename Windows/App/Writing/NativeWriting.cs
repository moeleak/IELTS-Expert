using System.ComponentModel;
using CommunityToolkit.WinUI.Controls;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Writing;

/// <summary>Writing with the controls of Windows, also used for every finished essay.</summary>
internal sealed partial class NativeWriting : UserControl, IEssayScreen
{
    private const double SmallestPane = 320, SplitterWidth = 10;

    private readonly WritingRun run;
    private readonly PackReader reader;
    private readonly AppSettings settings;
    private readonly ScreenHeader header;
    private readonly SidePanelLayout layout;
    private readonly ClockLabel clock = new();
    private readonly SubmitButton submit;
    private readonly ToggleButton history;
    private readonly Grid prompt = new() { Style = Styles.Find("PaneStyle") };
    private readonly AnswerBox essay = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Style = Styles.Find("EssayStyle") };
    private readonly SelectorBar tasks = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock words = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock saved = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel revisions = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private AnnotationScope? annotations;
    private ScrollViewer? page;
    private bool isConfirming;

    public NativeWriting(WritingRun run, PackReader reader, AppSettings settings, Action leave)
    {
        this.run = run;
        this.reader = reader;
        this.settings = settings;
        IsTabStop = false;
        header = new ScreenHeader(run.IsMock ? Subject.Writing.MockTitle : run.Task.Title, leave);
        submit = new SubmitButton(L.T("Done"), Submit);
        history = new ToggleButton { Height = 32, AllowFocusOnInteraction = false, Content = L.T("Previous Versions") };
        history.Click += (_, _) => ShowHistory();
        AutomationProperties.SetAutomationId(history, "essay-history");

        AutomationProperties.SetAutomationId(essay, "essay");
        AutomationProperties.SetName(essay, L.T("Your essay"));
        essay.TextChanged += (_, _) => run.Write(essay.Answer, run.Index);
        essay.Submitted += Submit;
        AutomationProperties.SetAutomationId(words, "word-count");

        var splitter = SidePanelLayout.Splitter();
        splitter.Width = SplitterWidth;
        var editor = Editor();
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(editor, 2);
        var panes = new Grid { ColumnDefinitions = { new() { Width = new GridLength(540, GridUnitType.Star), MinWidth = SmallestPane }, new() { Width = GridLength.Auto }, new() { Width = new GridLength(630, GridUnitType.Star), MinWidth = SmallestPane } }, Children = { prompt, splitter, editor } };
        layout = new SidePanelLayout(settings, panes, 2 * SmallestPane + SplitterWidth);
        Grid.SetRow(layout, 1);
        Content = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { header, layout } };

        ShowTask(keepsPosition: false);
        ShowState();
        ShowClock();
        run.PropertyChanged += OnRunChanged;
        settings.PropertyChanged += OnSettingsChanged;
    }

    public void Dispose()
    {
        run.PropertyChanged -= OnRunChanged;
        settings.PropertyChanged -= OnSettingsChanged;
        annotations?.Dispose();
        layout.Dispose();
        (layout.Panel as IDisposable)?.Dispose();
    }

    public async void Submit()
    {
        if (run.IsSubmitted || isConfirming) return;
        // The field reports its text a moment after typing.
        run.Write(essay.Answer, run.Index);
        if (!run.CanSubmit) return;
        isConfirming = true;
        if (await WritingDialogs.ConfirmSubmitAsync(run, this)) run.Submit();
        isConfirming = false;
    }

    public void TakeFocus() => essay.TakeCursor();

    // MARK: Layout

    private Grid Editor()
    {
        if (run.IsMock)
        {
            foreach (var (index, task) in run.Tasks.Index())
            {
                var item = new SelectorBarItem { Text = $"Task {task.Task}" };
                AutomationProperties.SetAutomationId(item, $"task-{index + 1}");
                tasks.Items.Add(item);
            }
            AutomationProperties.SetName(tasks, L.T("Task"));
            tasks.SelectionChanged += (_, _) => { if (tasks.SelectedItem is { } item) run.Index = tasks.Items.IndexOf(item); };
        }
        else
        {
            tasks.Visibility = Visibility.Collapsed;
            revisions.Children.Add(Controls.Button(L.T("Revise This Version"), () => run.StartNewDraft(keepsText: true), id: "revise-essay"));
            revisions.Children.Add(Controls.Button(L.T("Start Over"), () => run.StartNewDraft(keepsText: false), id: "restart-essay"));
        }
        AutomationProperties.SetAutomationId(saved, "essay-saved");
        // In a narrow pane, these need more than one line.
        var line = new WrapPanel { HorizontalSpacing = 16, VerticalSpacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { words, saved, revisions } };
        var status = new Grid { Padding = new Thickness(16, 8, 16, 8), MinHeight = 48, Children = { line } };
        var divider = new Border { Style = Styles.Find("HorizontalDividerStyle") };
        FrameworkElement[] parts = [tasks, essay, divider, status];
        var editor = new Grid { Style = Styles.Find("PaneStyle") };
        foreach (var (index, part) in parts.Index())
        {
            editor.RowDefinitions.Add(new RowDefinition { Height = part == essay ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetRow(part, index);
            editor.Children.Add(part);
        }
        return editor;
    }

    private void ShowHistory()
    {
        var old = layout.Panel as IDisposable;
        layout.Panel = history.IsChecked == true ? new EssayVersions(run.Store, run.Task.Id) : null;
        old?.Dispose();
    }

    // MARK: Updates

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AppSettings.TextSize)) ShowTask(keepsPosition: true);
    }

    private void OnRunChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(WritingRun.Index):
                ShowTask(keepsPosition: false);
                ShowWords();
                break;
            case nameof(WritingRun.Elapsed):
                ShowClock();
                break;
            case nameof(WritingRun.Texts):
                ShowText();
                ShowWords();
                break;
            case nameof(WritingRun.IsSubmitted) or nameof(WritingRun.IsSaved):
                ShowState();
                break;
        }
    }

    /// <summary>Shows another task, or the same one in another size.</summary>
    private void ShowTask(bool keepsPosition)
    {
        var position = keepsPosition ? page?.Position() ?? 0 : 0;
        var task = run.Task;
        header.Subtitle = run.IsMock ? $"Task {task.Task}" : task.TitleZh ?? $"Task {task.Task}";
        annotations?.Dispose();
        annotations = new AnnotationScope(run.Store, task.Id, notes: null);
        var advice = new TextBlock { Text = L.T("Spend about %lld minutes and write at least %lld words", task.Minutes, task.MinimumWords), FontSize = settings.TextSize, TextWrapping = TextWrapping.Wrap, Style = Styles.Find("SecondaryTextStyle") };
        var column = new StackPanel { Spacing = 14, Padding = new Thickness(24), Children = { advice } };
        column.AddTask(task, reader, annotations, theme: null, settings.TextSize);
        page = Scrolling.Page(column, "prompt", L.T("Task"), isText: true);
        page.Restore(position);
        prompt.Children.Clear();
        prompt.Children.Add(page);

        if (tasks.Items.Count > 0) tasks.SelectedItem = tasks.Items[run.Index];
        essay.FontSize = settings.TextSize;
        ShowText();
    }

    private void ShowText() => essay.Answer = run.Texts[run.Index];

    private void ShowWords()
    {
        var (count, needed) = (run.WordCount(run.Index), run.Task.MinimumWords);
        words.Text = L.T("%lld / %lld words", count, needed);
        words.Style = Styles.Find(count >= needed ? "CorrectTextStyle" : "SecondaryTextStyle");
        submit.Show(run.Progress);
        submit.IsEnabled = run.CanSubmit;
    }

    private void ShowState()
    {
        var items = new List<FrameworkElement> { new TextSizeButton(settings) };
        if (!run.IsSubmitted) items.Insert(0, clock);
        if (!run.IsMock) items.Add(history);
        if (!run.IsSubmitted) items.Add(submit);
        header.Show(items);
        essay.IsReadOnly = run.IsSubmitted;
        saved.Visibility = revisions.Visibility = Controls.Visible(run.IsSubmitted);
        saved.Text = run.IsSaved ? L.T("Saved to History. Time used: %@", Clock.Text(run.Elapsed)) : L.T("Not saved yet. Free up some space on the disk.");
        saved.Style = Styles.Find(run.IsSaved ? "CorrectTextStyle" : "WrongTextStyle");
        ShowWords();
    }

    private void ShowClock() => clock.Show(run.Remaining, isUrgent: run.Remaining < 300, run.Remaining < 0 ? L.T("Over time") : L.T("Time remaining"));
}
