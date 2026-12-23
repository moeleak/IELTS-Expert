using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Shared;

/// <summary>Short ways to create controls in code.</summary>
internal static class Controls
{
    public static Button Button(string title, Action clicked, bool isProminent = false, string? id = null)
    {
        var button = new Button { Content = title };
        if (isProminent) button.MakeProminent();
        if (id is not null) AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => clicked();
        return button;
    }

    /// <summary>
    /// Gives the main button of a screen the accent colour. WinUI draws every new button as if it could be clicked, and only then fades to the colours of a disabled one.
    /// With those colours in its style, a button that starts disabled doesn't flash.
    /// </summary>
    public static void MakeProminent(this Button button)
    {
        void Show() => button.Style = Styles.Find(button.IsEnabled ? "AccentButtonStyle" : "DisabledAccentButtonStyle");
        // Unlike the event, this also works before the button is in the window.
        button.RegisterPropertyChangedCallback(Control.IsEnabledProperty, (_, _) => Show());
        Show();
    }

    /// <summary>The same for a switch, which would first look turned off.</summary>
    public static T WithoutFlash<T>(this T toggle)
        where T : ToggleButton
    {
        void Show() => toggle.Style = Styles.Find(toggle.IsChecked == true ? "CheckedToggleButtonStyle" : "DefaultToggleButtonStyle");
        toggle.RegisterPropertyChangedCallback(ToggleButton.IsCheckedProperty, (_, _) => Show());
        Show();
        return toggle;
    }

    public static MenuFlyoutItem MenuItem(string title, Action clicked, string? id = null)
    {
        var item = new MenuFlyoutItem { Text = title };
        if (id is not null) AutomationProperties.SetAutomationId(item, id);
        item.Click += (_, _) => clicked();
        return item;
    }

    public static Visibility Visible(bool isVisible) => isVisible ? Visibility.Visible : Visibility.Collapsed;
}
