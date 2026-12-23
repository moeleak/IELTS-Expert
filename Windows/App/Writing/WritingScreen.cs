using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace IELTSExpert.Writing;

/// <summary>One of the two appearances.</summary>
internal interface IEssayScreen : IDisposable
{
    /// <summary>Puts the cursor into the essay.</summary>
    void TakeFocus();
}

/// <summary>A writing practice or mock exam. Writing uses the exam or native appearance according to the settings; a finished essay is always native.</summary>
internal sealed partial class WritingScreen : UserControl, IDisposable
{
    private readonly WritingRun run;
    private readonly PackReader reader;
    private readonly AppSettings settings;
    private readonly Action close;
    private bool isLeaving;

    public WritingScreen(WritingRun run, PackReader reader, AppSettings settings, Action close)
    {
        this.run = run;
        this.reader = reader;
        this.settings = settings;
        this.close = close;
        IsTabStop = false;
        ShowAppearance();
        settings.PropertyChanged += OnSettingsChanged;
        run.PropertyChanged += OnRunChanged;
        Shortcuts.Add(this, VirtualKey.Enter, VirtualKeyModifiers.Control, () => { if (!Dialogs.IsOpen(XamlRoot)) (Content as NativeWriting)?.Submit(); });
        Shortcuts.AddTextSizes(this, offset =>
        {
            if (Dialogs.IsOpen(XamlRoot)) return;
            if (Content is NativeWriting) settings.StepTextSize(offset);
            else if (Content is ComputerWriting { IsCovered: false }) settings.ExamTextSize = offset == 0 ? ExamTextSize.Regular : settings.ExamTextSize.Stepped(offset);
        });
    }

    public void Dispose()
    {
        settings.PropertyChanged -= OnSettingsChanged;
        run.PropertyChanged -= OnRunChanged;
        // First the screen, because a note may still be waiting to be saved.
        (Content as IEssayScreen)?.Dispose();
        run.Dispose();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AppSettings.ExamAppearance)) ShowAppearance();
    }

    private void OnRunChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(WritingRun.IsSubmitted)) return;
        ShowAppearance();
        // The button for another version has disappeared, and the text is not there yet.
        if (!run.IsSubmitted) DispatcherQueue.TryEnqueue(() => (Content as IEssayScreen)?.TakeFocus());
    }

    private void ShowAppearance()
    {
        var isComputer = settings.ExamAppearance == ExamAppearance.Computer && !run.IsSubmitted;
        if (isComputer ? Content is ComputerWriting : Content is NativeWriting) return;
        (Content as IEssayScreen)?.Dispose();
        Content = isComputer ? new ComputerWriting(run, reader, settings, LeaveAsync) : new NativeWriting(run, reader, settings, LeaveAsync);
    }

    /// <summary>A practice keeps its draft. A mock exam can only be submitted or thrown away.</summary>
    private async void LeaveAsync()
    {
        if (isLeaving) return;
        if (!run.IsMock || run.IsSubmitted)
        {
            close();
            return;
        }
        isLeaving = true;
        var dialog = Dialogs.LeavingMock(L.T("A writing mock exam can’t be continued later, so submit it before you leave."), L.T("Submit and Leave"));
        var result = await dialog.ShowUntilAsync(this, run, () => run.IsSubmitted);
        isLeaving = false;
        if (result == ContentDialogResult.None) return;
        if (result == ContentDialogResult.Primary) run.Submit();
        else run.Discard();
        close();
    }
}
