using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

public sealed partial class SettingRow : ContentControl
{
    private TextBlock? header, description;

    public SettingRow() => InitializeComponent();

    public string Header
    {
        get;
        set
        {
            field = value;
            Update();
        }
    } = "";

    public string Description
    {
        get;
        set
        {
            field = value;
            Update();
        }
    } = "";

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        header = (TextBlock)GetTemplateChild("HeaderText");
        description = (TextBlock)GetTemplateChild("DescriptionText");
        Update();
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        Update();
    }

    private void Update()
    {
        // The control has no text of its own that says what it is for.
        if (Content is (ToggleSwitch or ComboBox or Slider) and DependencyObject control) AutomationProperties.SetName(control, Header);
        if (header is null || description is null) return;
        header.Text = Header;
        description.Text = Description;
        description.Visibility = Controls.Visible(Description.Length > 0);
    }
}
