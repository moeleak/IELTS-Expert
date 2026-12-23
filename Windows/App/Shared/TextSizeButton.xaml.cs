using System.Globalization;
using IELTSExpert.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Shared;

public sealed partial class TextSizeButton : UserControl
{
    private readonly AppSettings settings;

    public TextSizeButton(AppSettings settings)
    {
        this.settings = settings;
        InitializeComponent();
        SizeFlyout.Opening += (_, _) => Toggled?.Invoke(true);
        SizeFlyout.Closed += (_, _) => Toggled?.Invoke(false);
        (SizeSlider.Minimum, SizeSlider.Maximum) = (AppSettings.SmallestTextSize, AppSettings.LargestTextSize);
        this.Follow(settings, name =>
        {
            if (name is not (null or nameof(AppSettings.TextSize))) return;
            SizeSlider.Value = settings.TextSize;
            SizeText.Text = settings.TextSize.ToString(CultureInfo.InvariantCulture);
            ResetButton.IsEnabled = settings.TextSize != AppSettings.StandardTextSize;
        });
    }

    /// <summary>Whether the slider is showing.</summary>
    public event Action<bool>? Toggled;

    private void ChangeSize(object sender, RangeBaseValueChangedEventArgs args)
    {
        // Setting the limits changes the value, too.
        if (IsLoaded) settings.TextSize = args.NewValue;
    }

    private void Reset(object sender, RoutedEventArgs args) => settings.StepTextSize(0);
}
