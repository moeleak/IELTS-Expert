using System.ComponentModel;
using System.Runtime.CompilerServices;
using IELTSExpert.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace IELTSExpert.Shared;

/// <summary>Shows dialogs one after the other, because a window can only have one at a time.</summary>
internal static class Dialogs
{
    private static readonly ConditionalWeakTable<XamlRoot, Task> Last = [];

    /// <param name="owner">Any element of the window.</param>
    public static async Task<ContentDialogResult> ShowAsync(this ContentDialog dialog, FrameworkElement owner)
    {
        // The window was closed in the meantime.
        if (owner.XamlRoot is not { } window) return ContentDialogResult.None;
        // Ctrl+Enter opens some dialogs. It must not answer them too when it is held a little longer.
        dialog.PreviewKeyDown += (_, args) => args.Handled |= args.Key == VirtualKey.Enter && args.KeyStatus.WasKeyDown;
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

    /// <summary>Asks before a mock exam is left. The primary button leaves it, the secondary one throws it away.</summary>
    public static ContentDialog LeavingMock(string message, string leave) => new()
    {
        Title = L.T("Leave the mock exam?"),
        Content = Message(message),
        // No button may be wider than a third of this, which is too little for the second one in a standard dialog.
        Resources = { ["ContentDialogMaxWidth"] = 640.0 },
        PrimaryButtonText = leave,
        SecondaryButtonText = L.T("Discard This Mock Exam"),
        CloseButtonText = L.T("Continue Exam"),
        DefaultButton = ContentDialogButton.Primary,
    };

    /// <summary>Shows a dialog about an exercise. It closes by itself when the exercise ends, for example because the time is up, since there is nothing left to ask then.</summary>
    /// <param name="update">Brings the dialog up to date when the exercise changes.</param>
    public static async Task<ContentDialogResult> ShowUntilAsync(this ContentDialog dialog, FrameworkElement owner, INotifyPropertyChanged exercise, Func<bool> hasEnded, Action? update = null)
    {
        void OnChanged(object? sender, PropertyChangedEventArgs args)
        {
            update?.Invoke();
            if (hasEnded()) dialog.Hide();
        }
        exercise.PropertyChanged += OnChanged;
        var result = await dialog.ShowAsync(owner);
        exercise.PropertyChanged -= OnChanged;
        return hasEnded() ? ContentDialogResult.None : result;
    }

    /// <summary>A large ring with the progress in the middle.</summary>
    /// <param name="progress">From 0 to 1.</param>
    public static Grid Ring(double progress, string label)
    {
        var text = new TextBlock { Text = label, Style = Styles.Find("SubtitleTextBlockStyle"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(text, "submit-progress");
        return new Grid { HorizontalAlignment = HorizontalAlignment.Center, Children = { new ProgressRing { Width = 92, Height = 92, IsIndeterminate = false, Maximum = 1, Value = progress }, text } };
    }

    /// <summary>A control in the template of a dialog that is open, such as the PrimaryButton.</summary>
    public static Control? Part(this ContentDialog dialog, string name) => VisualTreeHelper.GetChildrenCount(dialog) == 0 ? null : (VisualTreeHelper.GetChild(dialog, 0) as FrameworkElement)?.FindName(name) as Control;

    /// <summary>A dialog covers the window, so nothing below it may react to the keyboard.</summary>
    public static bool IsOpen(XamlRoot window) => VisualTreeHelper.GetOpenPopupsForXamlRoot(window).Any(popup => popup.Child is ContentDialog);

    private static TextBlock Message(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(block, "dialog-message");
        return block;
    }
}
