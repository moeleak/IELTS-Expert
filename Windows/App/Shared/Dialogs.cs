using System.Runtime.CompilerServices;
using IELTSExpert.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

/// <summary>Shows dialogs one after the other, because a window can only have one at a time.</summary>
internal static class Dialogs
{
    private static readonly ConditionalWeakTable<XamlRoot, Task> Last = [];

    /// <param name="owner">Any element of the window.</param>
    public static async Task<ContentDialogResult> ShowAsync(this ContentDialog dialog, FrameworkElement owner)
    {
        var window = owner.XamlRoot;
        var closed = new TaskCompletionSource();
        var previous = Last.TryGetValue(window, out var task) ? task : Task.CompletedTask;
        Last.AddOrUpdate(window, closed.Task);
        try
        {
            await previous;
            dialog.XamlRoot = window;
            dialog.RequestedTheme = owner.ActualTheme;
            dialog.Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
            return await dialog.ShowAsync();
        }
        finally { closed.SetResult(); }
    }

    public static Task NoticeAsync(FrameworkElement owner, string title, string message) =>
        new ContentDialog { Title = title, Content = Message(message), CloseButtonText = L.T("OK"), DefaultButton = ContentDialogButton.Close }.ShowAsync(owner);

    /// <summary>Asks before something that can't be undone. The safe choice is the default.</summary>
    public static async Task<bool> ConfirmAsync(FrameworkElement owner, string title, string message, string confirm) =>
        await new ContentDialog { Title = title, Content = Message(message), PrimaryButtonText = confirm, CloseButtonText = L.T("Cancel"), DefaultButton = ContentDialogButton.Close }.ShowAsync(owner) == ContentDialogResult.Primary;

    private static TextBlock Message(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(block, "dialog-message");
        return block;
    }
}
