using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Questions;

/// <summary>A radio button, checkbox or other switch that asks to be chosen instead of changing by itself. The session decides, and <see cref="Show"/> displays the result.</summary>
internal interface IOptionToggle
{
    Action? Chosen { get; set; }

    void Show(bool isChosen);
}

internal sealed partial class OptionRadio : RadioButton, IOptionToggle
{
    private bool isShowing;

    // The arrow keys check another button of the group without a click.
    public OptionRadio() => Checked += (_, _) => { if (!isShowing) Chosen?.Invoke(); };

    public Action? Chosen { get; set; }

    public void Show(bool isChosen)
    {
        isShowing = true;
        IsChecked = isChosen;
        isShowing = false;
    }

    protected override void OnToggle() => Chosen?.Invoke();
}

internal sealed partial class OptionCheckBox : CheckBox, IOptionToggle
{
    public Action? Chosen { get; set; }

    public void Show(bool isChosen) => IsChecked = isChosen;

    protected override void OnToggle() => Chosen?.Invoke();
}

/// <summary>A letter of the native appearance, to locate paragraphs and places on a map.</summary>
internal sealed partial class OptionLetter : ToggleButton, IOptionToggle
{
    public OptionLetter() => this.WithoutFlash();

    public Action? Chosen { get; set; }

    public void Show(bool isChosen) => IsChecked = isChosen;

    protected override void OnToggle() => Chosen?.Invoke();
}

internal static class OptionToggles
{
    /// <param name="group">Radio buttons with the same name belong together. Null for checkboxes.</param>
    /// <param name="name">For assistive apps, because the visible text lies on top of the button.</param>
    public static ToggleButton Create(string? group, string name, string id, Action chosen)
    {
        ToggleButton toggle = group is null ? new OptionCheckBox { Chosen = chosen } : new OptionRadio { GroupName = group, Chosen = chosen };
        toggle.AllowFocusOnInteraction = false;
        toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        toggle.VerticalAlignment = VerticalAlignment.Stretch;
        AutomationProperties.SetName(toggle, name);
        AutomationProperties.SetAutomationId(toggle, id);
        return toggle;
    }

    public static void Show(this ToggleButton toggle, bool isChosen) => ((IOptionToggle)toggle).Show(isChosen);
}
