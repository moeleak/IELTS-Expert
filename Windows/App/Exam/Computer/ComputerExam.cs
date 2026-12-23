using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Text;
using IELTSExpert.Listening;
using IELTSExpert.Questions;
using IELTSExpert.Reading;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Exam.Computer;

/// <summary>The exam-style screen for listening and reading.</summary>
internal sealed partial class ComputerExam : ComputerShell
{
    private readonly ExamRun run;
    private readonly PackReader reader;
    private readonly Action leave;
    private QuestionContext? context;
    private ScrollViewer? passage, questions;
    private ExamSplit? split;
    private double fraction = 0.5;
    /// <summary>Where both panes were before everything was built again.</summary>
    private (double Passage, double Questions) positions;

    public ComputerExam(ExamRun run, PackReader reader, AppSettings settings, Action leave)
        : base(settings, new ExamNotes([.. run.Session.Units.Select(unit => new NoteList.Source(unit.Id, unit.Part, unit))], run.Store))
    {
        this.run = run;
        this.reader = reader;
        this.leave = leave;
        Build();
        Session.PropertyChanged += OnSessionChanged;
        run.PropertyChanged += OnRunChanged;
        ShowNotice();
        // Opened at a certain question.
        if (Session.FocusRequest.Number is { } number) context?.Reveal(number);
    }

    private ExamSession Session => run.Session;

    protected override string Summary => $"You have answered {Session.AnsweredCount} of {Session.Numbers.Count} questions.";

    public override void Dispose()
    {
        Session.PropertyChanged -= OnSessionChanged;
        run.PropertyChanged -= OnRunChanged;
        context?.Dispose();
        base.Dispose();
    }

    protected override bool CanStep(int offset) => Session.CanStep(offset);
    protected override void Step(int offset) => Session.Step(offset);
    protected override void Submit() => run.Submit();
    protected override void Leave() => leave();

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        // The review replaces this screen.
        if (Session.IsReview) return;
        if (args.PropertyName == nameof(ExamSession.UnitIndex))
        {
            positions = default;
            ShowBody();
            ShowNavigation();
        }
        if (args.PropertyName == nameof(ExamSession.Current)) UpdateArrows();
    }

    private void OnRunChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ExamRun.HasStarted)) ShowNotice();
    }

    /// <summary>Listening doesn't start the clock or the audio until Play is clicked. The notice comes back when the sound fails.</summary>
    private void ShowNotice() => Cover(run.IsWaiting(ExamAppearance.Computer) ? new ListeningStart(run, leave) : null);

    // MARK: Header

    protected override FrameworkElement CreateStatus()
    {
        var time = new ExamTimeLabel(Theme);
        var playing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Theme.Icon("\uE995", 14), Theme.FixedLabel("Audio is Playing", 13) } };
        AutomationProperties.SetAutomationId(playing.Children[1], "mock-audio");
        var status = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Children = { time, playing } };
        void Update()
        {
            time.Show(Session.Remaining, Session.Elapsed);
            playing.Visibility = Controls.Visible(run.IsListening);
            time.Visibility = Controls.Visible(!run.IsListening);
        }
        status.Follow(Session, name => { if (name is null or nameof(ExamSession.Elapsed)) Update(); });
        if (run.Audio is { } audio) status.Follow(audio, name => { if (name is null or nameof(AudioPlayer.IsPlaying)) Update(); });
        return status;
    }

    /// <summary>The real exam has no playback controls; these only appear in practice.</summary>
    protected override FrameworkElement? CreateAccessory() => run.Audio is { } audio && !run.IsLiveMock
        ? new AudioBar(audio) { MaxWidth = 520, Foreground = Theme[color => color.Text] }
        : null;

    // MARK: Questions

    protected override void Prepare() => positions = (passage?.Position() ?? 0, questions?.Position() ?? 0);

    protected override FrameworkElement CreateBody()
    {
        if (split is not null) fraction = split.Fraction;
        context?.Dispose();
        context = new QuestionContext(run, reader, Theme, Theme.Points, Notes);
        (passage, split) = (null, null);
        var unit = Session.Unit;
        questions = QuestionsPane.Create(context, showsBanner: unit.Passage is null);
        questions.Restore(positions.Questions);
        if (unit.Passage is not { } text) return questions;
        passage = PassagePane.Create(context, text);
        passage.Restore(positions.Passage);
        split = new ExamSplit(Theme, passage, questions, fraction);
        Grid.SetRow(split, 1);
        return new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { new ExamBanner(Theme, unit.Part, unit.Instructions) { Margin = new Thickness(16) }, split } };
    }

    protected override FrameworkElement CreateNavigation() => new PartNavigation(Theme, Session, IsSubmitting, index =>
    {
        Session.ShowUnit(index);
        ShowSubmissionPage(false);
    });

    protected override Action? RememberFocus()
    {
        if (context is null || context.Fields.FirstOrDefault(pair => pair.Value.HasCursor) is not { Value: { } field } focused) return null;
        var (number, start, length) = (focused.Key, field.SelectionStart, field.SelectionLength);
        return () =>
        {
            if (context?.Fields.GetValueOrDefault(number) is not { } target) return;
            var current = context;
            target.WhenReady(() =>
            {
                // The field reports later that it has the focus.
                void OnFocus(object sender, RoutedEventArgs args)
                {
                    target.GotFocus -= OnFocus;
                    current.IsRestoringFocus = false;
                }
                current.IsRestoringFocus = true;
                target.GotFocus += OnFocus;
                if (!target.Focus(FocusState.Programmatic)) OnFocus(target, new RoutedEventArgs());
                target.Select(start, length);
            });
        };
    }
}
