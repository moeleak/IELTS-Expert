using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

/// <summary>Short ways to create controls in code.</summary>
internal static class Controls
{
    public static Button Button(string title, Action clicked, bool isProminent = false, string? id = null)
    {
        var button = new Button { Content = title };
        if (isProminent) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        if (id is not null) AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => clicked();
        return button;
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
