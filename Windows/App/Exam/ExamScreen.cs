using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Exam.Native;
using IELTSExpert.Review;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace IELTSExpert.Exam;

/// <summary>A listening or reading attempt. Answering uses the exam or native appearance according to the settings; reviews are always native.</summary>
internal sealed partial class ExamScreen : UserControl, IDisposable
{
    private readonly ExamRun run;
    private readonly PackReader reader;
    private readonly AppSettings settings;
    private readonly Navigator navigator;
    private bool isLeaving;

    public ExamScreen(ExamRun run, PackReader reader, AppSettings settings, Navigator navigator)
    {
        this.run = run;
        this.reader = reader;
        this.settings = settings;
        this.navigator = navigator;
        IsTabStop = false;
        ShowAppearance();
        settings.PropertyChanged += OnSettingsChanged;
        run.Session.PropertyChanged += OnSessionChanged;
        AddShortcuts();
    }

    /// <summary>The appearance of the exam can only be chosen for answering.</summary>
    private ExamAppearance Appearance => run.Session.IsReview ? ExamAppearance.Native : settings.ExamAppearance;

    public void Dispose()
    {
        settings.PropertyChanged -= OnSettingsChanged;
        run.Session.PropertyChanged -= OnSessionChanged;
        // First the screen, because a note may still be waiting to be saved.
        (Content as IDisposable)?.Dispose();
        run.Dispose();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AppSettings.ExamAppearance)) ShowAppearance();
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ExamSession.Grade)) ShowAppearance();
    }

    private void ShowAppearance()
    {
        // The native screen turns into the review by itself.
        if (Appearance == ExamAppearance.Computer ? Content is ComputerExam : Content is NativeExam) return;
        (Content as IDisposable)?.Dispose();
        Content = Appearance == ExamAppearance.Computer ? new ComputerExam(run, reader, settings, LeaveAsync) : new NativeExam(run, reader, settings, navigator, LeaveAsync);
        // Listening in the exam style starts with a click on Play.
        if (!run.IsWaiting(Appearance)) run.Start();
    }

    private async void LeaveAsync()
    {
        if (isLeaving) return;
        isLeaving = true;
        if (!run.AsksBeforeLeaving || await ExamDialogs.ConfirmLeavingAsync(run, this)) navigator.Close();
        isLeaving = false;
    }

    // MARK: Shortcuts

    /// <summary>They must not reach what a dialog, the options or the notice before a listening test cover.</summary>
    private bool IsCovered => Content is ComputerExam { IsCovered: true } || Dialogs.IsOpen(XamlRoot);

    private void AddShortcuts()
    {
        const VirtualKeyModifiers control = VirtualKeyModifiers.Control;
        void Add(VirtualKey key, VirtualKeyModifiers modifiers, Action perform) => Shortcuts.Add(this, key, modifiers, () => { if (!IsCovered) perform(); });

        var session = run.Session;
        Add(Shortcuts.LeftBracket, control, () => session.Move(-1));
        Add(Shortcuts.RightBracket, control, () => session.Move(1));
        Add(VirtualKey.D, control, () => { if (!session.IsReview && session.Current is { } current) session.ToggleFlag(current); });
        Add(VirtualKey.P, control, () => run.ControllableAudio(Appearance)?.Toggle());
        // A review has nothing to type. The sentences of the transcript are played with Enter.
        Shortcuts.AddSpace(
            this,
            focused => session.IsReview && !IsCovered && run.ControllableAudio(Appearance) is not null && (focused is SentenceButton || !Shortcuts.NeedsSpace(focused)),
            () => run.ControllableAudio(Appearance)?.Toggle());
        Add(VirtualKey.Left, VirtualKeyModifiers.Menu, () => run.ControllableAudio(Appearance)?.Skip(-5));
        Add(VirtualKey.Right, VirtualKeyModifiers.Menu, () => run.ControllableAudio(Appearance)?.Skip(5));
        Add(VirtualKey.Enter, control, () => (Content as NativeExam)?.Submit());
        Shortcuts.AddTextSizes(this, offset =>
        {
            if (Dialogs.IsOpen(XamlRoot)) return;
            if (Appearance == ExamAppearance.Native) settings.StepTextSize(offset);
            else settings.ExamTextSize = offset == 0 ? ExamTextSize.Regular : settings.ExamTextSize.Stepped(offset);
        });
    }
}
