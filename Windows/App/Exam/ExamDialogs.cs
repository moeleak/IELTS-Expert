using System.ComponentModel;
using CommunityToolkit.WinUI.Controls;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Exam;

internal static class ExamDialogs
{
    /// <summary>A check before submitting: lists unanswered and flagged questions; click a number to jump to it.</summary>
    public static async Task ConfirmSubmitAsync(ExamRun run, FrameworkElement owner)
    {
        var session = run.Session;
        var missing = session.Numbers.Where(number => !session.IsAnswered(number)).ToList();
        var total = session.Numbers.Count;
        var time = new TextBlock { Style = Styles.Find("SecondaryTextStyle"), HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetAutomationId(time, "dialog-message");
        void ShowTime() => time.Text = session.Remaining is { } remaining ? L.T("%@ remaining", Clock.Text(remaining)) : L.T("Time used: %@", Clock.Text(session.Elapsed));
        ShowTime();
        var column = new StackPanel { Spacing = 16, MinWidth = 320, Children = { Ring(total - missing.Count, total), time } };
        var dialog = new ContentDialog
        {
            Title = missing.Count == 0 ? L.T("All questions answered") : L.T("%lld unanswered", missing.Count),
            Content = new ScrollViewer { Content = column },
            PrimaryButtonText = L.T("Submit"),
            CloseButtonText = L.T("Keep Working"),
            DefaultButton = ContentDialogButton.Primary,
        };
        int? target = null;
        void GoTo(int number)
        {
            target = number;
            dialog.Hide();
        }
        if (missing.Count > 0) column.Children.Add(Chips(L.T("Not answered"), missing, "\uEA3A", GoTo));
        if (session.Flagged.Count > 0) column.Children.Add(Chips(L.T("Flagged"), session.Flagged.Order(), "\uEB4B", GoTo));

        void Update(object? sender, PropertyChangedEventArgs args) { if (args.PropertyName == nameof(ExamSession.Elapsed)) ShowTime(); }
        session.PropertyChanged += Update;
        var result = await dialog.ShowDuringAsync(session, owner);
        session.PropertyChanged -= Update;
        if (target is { } chosen) session.GoTo(chosen);
        else if (result == ContentDialogResult.Primary) run.Submit();
    }

    /// <summary>Asks before a mock exam is left.</summary>
    /// <returns>Whether to leave now.</returns>
    public static async Task<bool> ConfirmLeavingAsync(ExamRun run, FrameworkElement owner)
    {
        switch (await Dialogs.LeavingMock(L.T("Save it to continue from this point later in History."), L.T("Save and Leave")).ShowDuringAsync(run.Session, owner))
        {
            case ContentDialogResult.Primary: return true;
            case ContentDialogResult.Secondary:
                run.Discard();
                return true;
            default: return false;
        }
    }

    /// <summary>The time may run out while a dialog is open. The answers are submitted then, and there is nothing left to ask.</summary>
    private static async Task<ContentDialogResult> ShowDuringAsync(this ContentDialog dialog, ExamSession session, FrameworkElement owner)
    {
        void Close(object? sender, PropertyChangedEventArgs args) { if (session.IsReview) dialog.Hide(); }
        session.PropertyChanged += Close;
        var result = await dialog.ShowAsync(owner);
        session.PropertyChanged -= Close;
        return session.IsReview ? ContentDialogResult.None : result;
    }

    private static Grid Ring(int answered, int total)
    {
        var text = new TextBlock { Text = $"{answered}/{total}", Style = Styles.Find("SubtitleTextBlockStyle"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(text, "submit-progress");
        return new Grid { HorizontalAlignment = HorizontalAlignment.Center, Children = { new ProgressRing { Width = 92, Height = 92, IsIndeterminate = false, Maximum = Math.Max(1, total), Value = answered }, text } };
    }

    private static StackPanel Chips(string title, IEnumerable<int> numbers, string glyph, Action<int> clicked)
    {
        var chips = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        foreach (var number in numbers)
        {
            var chip = Controls.Button($"{number}", () => clicked(number), id: $"go-to-{number}");
            (chip.Width, chip.Height, chip.Padding) = (36, 28, default);
            var help = L.T("Go to question %lld", number);
            AutomationProperties.SetName(chip, help);
            ToolTipService.SetToolTip(chip, help);
            chips.Children.Add(chip);
        }
        var icon = new TextBlock { Text = glyph, FontFamily = Styles.Symbols, FontSize = 12, Style = Styles.Find("SecondaryTextStyle"), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var label = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Style = Styles.Find("SecondaryTextStyle") };
        return new StackPanel { Spacing = 8, Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { icon, label } }, chips } };
    }
}
