using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Shared;

/// <summary>For everyone who uses the app with the keyboard or a screen reader.</summary>
internal static class Focusing
{
    /// <summary>Gives a new control the keyboard. WinUI looks for another control by itself when the last one disappears, so this waits until the change is complete.</summary>
    public static void FocusWhenLoaded(this Control control) => control.Loaded += (_, _) => control.DispatcherQueue.TryEnqueue(() => control.Focus(FocusState.Programmatic));

    /// <summary>Whether something in a view has the keyboard. When it disappears, WinUI gives the keyboard to any other control of the window.</summary>
    public static bool ContainsFocus(this UIElement view)
    {
        if (view.XamlRoot is not { } window) return false;
        var element = FocusManager.GetFocusedElement(window) as DependencyObject;
        while (element is not null && element != view) element = VisualTreeHelper.GetParent(element);
        return element is not null;
    }

    /// <summary>Lets screen readers read a message that appears somewhere else than at the focus.</summary>
    /// <param name="source">A control that is visible.</param>
    public static void Announce(this Control source, string message) =>
        FrameworkElementAutomationPeer.CreatePeerForElement(source)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, message, "message");
}
