using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Listening;
using IELTSExpert.Questions;
using IELTSExpert.Reading;
using IELTSExpert.Review;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Exam.Native;

/// <summary>The screen with the controls of Windows, also used for every review.</summary>
internal sealed partial class NativeExam : UserControl, IDisposable
{
    /// <summary>The smallest widths of both panes, without and with the explanations next to them.</summary>
    private static readonly (double Leading, double Trailing) Panes = (320, 380), NarrowPanes = (270, 300);
    private const double SplitterWidth = 10;

    private readonly ExamRun run;
    private readonly PackReader reader;
    private readonly AppSettings settings;
    private readonly Navigator navigator;
    private readonly ScreenHeader header;
    private readonly Grid audio = new(), panes = new(), strip = new();
    private readonly SidePanelLayout layout;
    private readonly ClockLabel clock = new();
    private readonly SubmitButton submit;
    private readonly ToggleButton explanations;
    private QuestionContext? context;
    private ScrollViewer? leading, trailing;
    private bool isConfirming;

    public NativeExam(ExamRun run, PackReader reader, AppSettings settings, Navigator navigator, Action leave)
    {
        this.run = run;
        this.reader = reader;
        this.settings = settings;
        this.navigator = navigator;
        IsTabStop = false;
        header = new ScreenHeader(run.Title, leave);
        submit = new SubmitButton(L.T("Submit"), Submit);
        explanations = new ToggleButton { Height = 32, AllowFocusOnInteraction = false, IsChecked = true, Content = L.T("Explanation") }.WithoutFlash();
        explanations.Click += (_, _) => ShowPanel();
        AutomationProperties.SetAutomationId(explanations, "toggle-explanations");
        ToolTipService.SetToolTip(explanations, L.T("Show or hide explanations"));

        var divider = new Border { Style = Styles.Find("HorizontalDividerStyle") };
        var main = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } }, Children = { audio, panes, divider, strip } };
        Grid.SetRow(panes, 1);
        Grid.SetRow(divider, 2);
        Grid.SetRow(strip, 3);
        layout = new SidePanelLayout(settings, main, NarrowPanes.Leading + NarrowPanes.Trailing + SplitterWidth);
        Grid.SetRow(layout, 1);
        Content = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { header, layout } };
        Build();
        run.Session.PropertyChanged += OnSessionChanged;
        settings.PropertyChanged += OnSettingsChanged;
        // Opened at a certain question.
        if (Session.FocusRequest.Number is { } number) context?.Reveal(number);
    }

    private ExamSession Session => run.Session;

    public void Dispose()
    {
        Session.PropertyChanged -= OnSessionChanged;
        settings.PropertyChanged -= OnSettingsChanged;
        context?.Dispose();
        layout.Dispose();
    }

    public async void Submit()
    {
        if (Session.IsReview || isConfirming) return;
        isConfirming = true;
        await ExamDialogs.ConfirmSubmitAsync(run, this);
        isConfirming = false;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(AppSettings.TextSize)) return;
        var restore = context?.RememberFocus();
        ShowPanes(keepsPosition: true);
        if (context is not null) restore?.Invoke(context);
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(ExamSession.Elapsed):
                ShowClock();
                break;
            case nameof(ExamSession.Responses):
                ShowProgress();
                break;
            case nameof(ExamSession.UnitIndex):
                ShowPanes(keepsPosition: false);
                ShowProgress();
                break;
            case nameof(ExamSession.Grade):
                Build();
                break;
        }
    }

    /// <summary>Creates everything that is different in a review.</summary>
    private void Build()
    {
        // The slider takes the cursor out of the field, which another one has replaced when it closes.
        var sizes = new TextSizeButton(settings);
        Action<QuestionContext>? restore = null;
        sizes.Toggled += isOpen =>
        {
            if (isOpen) restore = context?.RememberFocus();
            else if (context is not null) restore?.Invoke(context);
        };
        if (Session.IsReview)
        {
            var items = new List<FrameworkElement> { sizes };
            if (run.CanRetake) items.Add(Retake());
            items.Add(explanations);
            header.Show(items);
        }
        else
        {
            header.Show(clock, sizes, submit);
        }
        audio.Children.Clear();
        if (run.Audio is { } recording)
        {
            var bar = new AudioBar(recording, run.IsLiveMock ? run : null);
            // WinUI would choose the button that leaves the review, and the space bar would press it.
            if (Session.IsReview) bar.TakeFocus();
            audio.Children.Add(bar);
            audio.Children.Add(new Border { Style = Styles.Find("HorizontalDividerStyle"), VerticalAlignment = VerticalAlignment.Bottom });
        }
        strip.Children.Clear();
        strip.Children.Add(new NumberStrip(Session));
        ShowPanes(keepsPosition: true);
        ShowClock();
        ShowProgress();
    }

    private Button Retake()
    {
        var retake = Controls.Button(L.T("Retake"), () =>
        {
            // The last attempt is submitted, so closing and opening starts a new one.
            var id = Session.Unit.Id;
            navigator.Close();
            navigator.Open(new Activity.Practice(id));
        }, id: "retake");
        retake.Height = 32;
        return retake;
    }

    private void ShowClock()
    {
        var remaining = Session.Remaining;
        clock.Show(remaining ?? Session.Elapsed, isUrgent: remaining < 300, remaining is null ? L.T("Time used") : L.T("Time remaining"));
    }

    private void ShowProgress()
    {
        header.Subtitle = run.Summary;
        submit.Show((double)Session.AnsweredCount / Math.Max(1, Session.Numbers.Count));
    }

    /// <param name="keepsPosition">False for another part, which starts at the top.</param>
    private void ShowPanes(bool keepsPosition)
    {
        var (left, right) = keepsPosition ? (leading?.Position() ?? 0, trailing?.Position() ?? 0) : (0, 0);
        var widths = panes.ColumnDefinitions.Count == 3 ? (panes.ColumnDefinitions[0].Width, panes.ColumnDefinitions[2].Width) : (new GridLength(540, GridUnitType.Star), new GridLength(630, GridUnitType.Star));
        context?.Dispose();
        context = new QuestionContext(run, reader, theme: null, settings.TextSize);
        trailing = QuestionsPane.Create(context);
        trailing.Restore(right);
        leading = Session.Unit.Passage is { } passage ? PassagePane.Create(context, passage)
            : Session.IsReview && run.Transcripts.TryGetValue(Session.Unit.Id, out var transcript) ? TranscriptPane.Create(context, transcript)
            : null;
        leading?.Restore(left);

        panes.Children.Clear();
        panes.ColumnDefinitions.Clear();
        var questions = Pane(trailing);
        if (leading is not null)
        {
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = widths.Item1 });
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = widths.Item2 });
            var splitter = SidePanelLayout.Splitter();
            splitter.Width = SplitterWidth;
            Grid.SetColumn(splitter, 1);
            Grid.SetColumn(questions, 2);
            panes.Children.Add(Pane(leading));
            panes.Children.Add(splitter);
        }
        panes.Children.Add(questions);
        ShowPanel();
    }

    private static Grid Pane(ScrollViewer page) => new() { Style = Styles.Find("PaneStyle"), Children = { page } };

    private void ShowPanel()
    {
        var isShown = Session.IsReview && explanations.IsChecked == true;
        layout.Panel = isShown && context is not null ? ExplanationPanel.Create(context) : null;
        if (panes.ColumnDefinitions.Count < 3) return;
        var (left, right) = isShown ? NarrowPanes : Panes;
        (panes.ColumnDefinitions[0].MinWidth, panes.ColumnDefinitions[2].MinWidth) = (left, right);
    }
}
