using System.Globalization;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Settings;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Settings;

public sealed partial class AppearanceSettings : UserControl
{
    private readonly AppSettings settings;
    private readonly List<(ExamAppearance Appearance, RadioButton Button, ContentControl Preview)> cards = [];
    private readonly bool isReady;

    public AppearanceSettings(AppSettings settings)
    {
        this.settings = settings;
        InitializeComponent();
        foreach (var appearance in Enum.GetValues<ExamAppearance>()) AddCard(appearance);
        // The options of an exam are in English, but here they are translated.
        ContrastBox.ItemsSource = new[] { L.T("Black on White"), L.T("White on Black"), L.T("Yellow on Black") };
        ExamSizeBox.ItemsSource = new[] { L.T("Regular"), L.T("Large"), L.T("Extra Large") };
        (SizeSlider.Minimum, SizeSlider.Maximum) = (AppSettings.SmallestTextSize, AppSettings.LargestTextSize);
        Update(null);
        isReady = true;
        this.Follow(settings, Update);
    }

    private void AddCard(ExamAppearance appearance)
    {
        var preview = new ContentControl { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Height = 132 };
        var button = new RadioButton { Content = appearance.Label, GroupName = "exam-style" };
        button.Click += (_, _) => settings.ExamAppearance = appearance;
        // The picture belongs to the button, too.
        preview.Tapped += (_, _) => settings.ExamAppearance = appearance;
        AutomationProperties.SetAutomationId(button, $"appearance-{appearance.ToString().ToLowerInvariant()}");
        var card = new StackPanel { Spacing = 8, Children = { preview, button } };
        Grid.SetColumn(card, Styles.Children.Count);
        Styles.Children.Add(card);
        cards.Add((appearance, button, preview));
    }

    private void Update(string? name)
    {
        if (name is not (null or nameof(AppSettings.ExamAppearance) or nameof(AppSettings.ExamContrast) or nameof(AppSettings.ExamTextSize) or nameof(AppSettings.TextSize))) return;
        var chosen = settings.ExamAppearance;
        foreach (var (appearance, button, preview) in cards)
        {
            button.IsChecked = appearance == chosen;
            if (name is not nameof(AppSettings.TextSize)) preview.Content = AppearancePreview.Create(appearance, settings.ExamContrast, appearance == chosen);
        }
        Summary.Text = chosen.Summary;
        ExamOptions.Visibility = Controls.Visible(chosen == ExamAppearance.Computer);
        ContrastBox.SelectedIndex = Array.IndexOf(Enum.GetValues<ExamContrast>(), settings.ExamContrast);
        ExamSizeBox.SelectedIndex = Array.IndexOf(Enum.GetValues<ExamTextSize>(), settings.ExamTextSize);
        // Everything but answering in the exam style uses this size.
        NativeTitle.Text = chosen == ExamAppearance.Computer ? L.T("Reviews, Intensive Listening and Recall") : L.T("Windows");
        SizeSlider.Value = settings.TextSize;
        SizeText.Text = settings.TextSize.ToString(CultureInfo.InvariantCulture);
    }

    private void ChooseContrast(object sender, SelectionChangedEventArgs args)
    {
        if (isReady && ContrastBox.SelectedIndex >= 0) settings.ExamContrast = Enum.GetValues<ExamContrast>()[ContrastBox.SelectedIndex];
    }

    private void ChooseExamSize(object sender, SelectionChangedEventArgs args)
    {
        if (isReady && ExamSizeBox.SelectedIndex >= 0) settings.ExamTextSize = Enum.GetValues<ExamTextSize>()[ExamSizeBox.SelectedIndex];
    }

    private void ChangeSize(object sender, RangeBaseValueChangedEventArgs args)
    {
        if (isReady) settings.TextSize = args.NewValue;
    }
}
