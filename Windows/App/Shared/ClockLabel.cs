using IELTSExpert.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

/// <summary>The time in the header of an exercise.</summary>
internal sealed partial class ClockLabel : UserControl
{
    private readonly TextBlock text = new() { VerticalAlignment = VerticalAlignment.Center };

    public ClockLabel()
    {
        IsTabStop = false;
        Margin = new Thickness(0, 0, 8, 0);
        var icon = new FontIcon { Glyph = "\uE823", FontSize = 14 };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        AutomationProperties.SetAutomationId(text, "clock");
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { icon, text } };
    }

    /// <param name="seconds">Negative after the time is over.</param>
    /// <param name="label">What the time means, for assistive apps.</param>
    public void Show(double seconds, bool isUrgent, string label)
    {
        var time = seconds < 0 ? $"+{CoreMethods.ClockText(-seconds)}" : CoreMethods.ClockText(seconds);
        if (text.Text == time) return;
        text.Text = time;
        text.Style = Styles.Find(isUrgent ? "WrongTextStyle" : "SecondaryTextStyle");
        AutomationProperties.SetName(text, time);
        AutomationProperties.SetHelpText(text, label);
        ToolTipService.SetToolTip(this, label);
    }
}
