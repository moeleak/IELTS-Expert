using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Text;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using IELTSExpert.Writing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Exam.Computer;

/// <summary>The exam-style screen for writing.</summary>
internal sealed partial class ComputerWriting : ComputerShell
{
    private readonly WritingRun run;
    private readonly PackReader reader;
    private readonly Action leave;
    private AnnotationScope? annotations;
    private AnswerBox? essay;
    private ScrollViewer? prompt;
    private ExamSplit? split;
    private double fraction = 0.5;
    /// <summary>Where the task was before everything was built again.</summary>
    private double position;

    public ComputerWriting(WritingRun run, PackReader reader, AppSettings settings, Action leave)
        : base(settings, new ExamNotes([.. run.Tasks.Select(task => new NoteList.Source(task.Id, task.Task, Unit: null))], run.Store))
    {
        this.run = run;
        this.reader = reader;
        this.leave = leave;
        Build();
        run.PropertyChanged += OnRunChanged;
    }

    protected override string Summary => string.Join(' ', run.Tasks.Index().Select(item => $"Part {item.Item.Task}: {run.WordCount(item.Index)} words."));

    public override void Dispose()
    {
        run.PropertyChanged -= OnRunChanged;
        annotations?.Dispose();
        base.Dispose();
    }

    protected override bool CanStep(int offset) => run.Index + offset >= 0 && run.Index + offset < run.Tasks.Count;
    protected override void Step(int offset) => run.Index += offset;
    protected override void Submit() => run.Submit();
    protected override void Leave() => leave();

    private void OnRunChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(WritingRun.Index)) return;
        position = 0;
        ShowBody();
        ShowNavigation();
    }

    protected override FrameworkElement CreateStatus()
    {
        var time = new ExamTimeLabel(Theme) { HorizontalAlignment = HorizontalAlignment.Left };
        time.Follow(run, name => { if (name is null or nameof(WritingRun.Elapsed)) time.Show(run.Remaining, run.Elapsed); });
        return time;
    }

    protected override void Prepare() => position = prompt?.Position() ?? 0;

    protected override FrameworkElement CreateBody()
    {
        if (split is not null) fraction = split.Fraction;
        annotations?.Dispose();
        annotations = new AnnotationScope(run.Store, run.Task.Id, Notes);
        var task = run.Task;
        var column = new StackPanel { Spacing = 24, Padding = new Thickness(16, 24, 32, 24) };
        column.AddTask(task, reader, annotations, Theme, Theme.Points);
        prompt = Scrolling.Page(column, "prompt", $"Part {task.Task}");
        prompt.Restore(position);
        split = new ExamSplit(Theme, prompt, Editor(run.Index), fraction);
        Grid.SetRow(split, 1);
        var banner = new ExamBanner(Theme, task.Task, [new Core.Model.Inline.Text($"You should spend about {task.Minutes} minutes on this task. Write at least {task.MinimumWords} words.")]) { Margin = new Thickness(16) };
        return new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { banner, split } };
    }

    protected override FrameworkElement CreateNavigation() => new TaskNavigation(Theme, run, IsSubmitting, index =>
    {
        run.Index = index;
        ShowSubmissionPage(false);
    });

    protected override Action? RememberFocus()
    {
        if (essay is not { HasCursor: true } field) return null;
        var (start, length) = (field.SelectionStart, field.SelectionLength);
        return () =>
        {
            if (essay is not { } target) return;
            target.WhenReady(() =>
            {
                target.Focus(FocusState.Programmatic);
                target.Select(start, length);
            });
        };
    }

    private Grid Editor(int index)
    {
        var field = new AnswerBox
        {
            Style = Styles.Find("ExamTextBoxStyle"),
            Answer = run.Texts[index],
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = ExamTheme.Font,
            FontSize = Theme.Points,
            Padding = new Thickness(12, 10, 12, 10),
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Foreground = Theme[color => color.Text],
            Background = Theme[color => color.Background],
            BorderBrush = Theme[color => color.Essay],
            SelectionHighlightColor = Theme[color => color.Selection],
        };
        ScrollViewer.SetVerticalScrollBarVisibility(field, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollMode(field, ScrollMode.Disabled);
        AutomationProperties.SetAutomationId(field, "essay");
        AutomationProperties.SetName(field, "Your essay");
        var words = Theme.Label("");
        words.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetAutomationId(words, "word-count");
        void ShowWords() => words.Text = $"Words: {run.WordCount(index)}";
        ShowWords();
        field.TextChanged += (_, _) =>
        {
            run.Write(field.Answer, index);
            ShowWords();
        };
        field.GotFocus += (_, _) => field.BorderBrush = Theme[color => color.EssayFocused];
        field.LostFocus += (_, _) => field.BorderBrush = Theme[color => color.Essay];
        essay = field;
        Grid.SetRow(words, 1);
        return new Grid
        {
            RowSpacing = 10,
            // Leaves room for the arrows in the bottom right corner.
            Padding = new Thickness(32, 24, 32, 104),
            RowDefinitions = { new(), new() { Height = GridLength.Auto } },
            Children = { field, words },
        };
    }
}
