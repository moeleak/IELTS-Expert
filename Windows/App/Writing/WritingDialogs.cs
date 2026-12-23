using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Text;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace IELTSExpert.Writing;

internal static class WritingDialogs
{
    /// <summary>Shows how much was written before the essays are finished.</summary>
    /// <returns>Whether to finish now.</returns>
    public static async Task<bool> ConfirmSubmitAsync(WritingRun run, FrameworkElement owner)
    {
        var isShort = run.Tasks.Index().Any(item => run.WordCount(item.Index) < item.Item.MinimumWords);
        var time = new TextBlock { Style = Styles.Find("SecondaryTextStyle"), HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetAutomationId(time, "dialog-message");
        void ShowTime() => time.Text = L.T("Time used: %@", Clock.Text(run.Elapsed));
        ShowTime();
        var column = new StackPanel { Spacing = 16, MinWidth = 320, Children = { Dialogs.Ring(run.Progress, run.Progress.ToString("P0", L.Culture)), time } };
        var tasks = new StackPanel { Spacing = 8 };
        foreach (var (index, task) in run.Tasks.Index())
        {
            var count = new TextBlock { Text = L.T("%lld / %lld words", run.WordCount(index), task.MinimumWords), HorizontalAlignment = HorizontalAlignment.Right };
            tasks.Children.Add(new Grid { Children = { new TextBlock { Text = $"Task {task.Task}" }, count } });
        }
        column.Children.Add(tasks);
        var dialog = new ContentDialog
        {
            Title = isShort ? L.T("You’re below the word count") : L.T("You’ve reached the word count"),
            Content = column,
            PrimaryButtonText = L.T("Done"),
            CloseButtonText = L.T("Keep Writing"),
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowUntilAsync(owner, run, () => run.IsSubmitted, ShowTime) == ContentDialogResult.Primary;
    }

    /// <summary>Shows a finished essay.</summary>
    public static async Task ShowEssayAsync(Essay essay, string title, FrameworkElement owner)
    {
        var details = new TextBlock { Text = L.T("%@, %lld words, time used: %@", Labels.LongDate(essay.SubmittedAt ?? essay.UpdatedAt), WordCounter.Count(essay.Text), Clock.Text(essay.Elapsed)), Style = Styles.Find("SecondaryTextStyle"), TextWrapping = TextWrapping.Wrap };
        // The text of an essay can be long, and a read-only field scrolls and can be selected and copied.
        var text = new Questions.AnswerBox { Answer = essay.Text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = Math.Clamp(owner.XamlRoot.Size.Height - 320, 160, 420) };
        ScrollViewer.SetVerticalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        AutomationProperties.SetAutomationId(text, "essay-text");
        AutomationProperties.SetName(text, L.T("Your essay"));
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new StackPanel { Spacing = 12, Width = 540, Children = { details, text } },
            PrimaryButtonText = L.T("Copy All"),
            CloseButtonText = L.T("Done"),
            DefaultButton = ContentDialogButton.Close,
            Resources = { ["ContentDialogMaxWidth"] = 620.0 },
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            // The essay stays open after copying.
            args.Cancel = true;
            var package = new DataPackage();
            package.SetText(essay.Text);
            Clipboard.SetContent(package);
        };
        await dialog.ShowAsync(owner);
    }
}
