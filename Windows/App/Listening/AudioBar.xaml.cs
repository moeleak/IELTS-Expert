using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;

namespace IELTSExpert.Listening;

public sealed partial class AudioBar : UserControl
{
    /// <summary>With a slider that is still long enough to be used.</summary>
    private const double WidthOfAllControls = 440;

    private readonly AudioPlayer audio;
    /// <summary>A mock exam whose recording plays once, without any controls. Null in a practice.</summary>
    private readonly ExamRun? mock;
    private readonly Action toggle;
    private bool isUpdating;

    /// <param name="toggle">Plays and pauses in another way than the player does by itself.</param>
    public AudioBar(AudioPlayer audio, ExamRun? mock = null, Action? toggle = null)
    {
        this.audio = audio;
        this.mock = mock;
        this.toggle = toggle ?? audio.Toggle;
        InitializeComponent();
        Position.ThumbToolTipValueConverter = new TimeConverter();
        foreach (var rate in AudioPlayer.Rates) Speeds.Items.Add($"{rate.ToString(L.Culture)}×");
        this.Follow(audio, Update);
    }

    /// <summary>Gives the play button the keyboard as soon as it is visible.</summary>
    public void TakeFocus() => PlayButton.FocusWhenLoaded();

    private void Update(string? name)
    {
        isUpdating = true;
        if (name is null or nameof(AudioPlayer.IsPlaying))
        {
            var title = audio.IsPlaying ? L.T("Pause") : L.T("Play");
            PlayIcon.Glyph = audio.IsPlaying ? "\uF8AE" : "\uF5B0";
            AutomationProperties.SetName(PlayButton, title);
            ToolTipService.SetToolTip(PlayButton, title);
            LockedIcon.Glyph = audio.IsPlaying ? "\uE995" : "\uE74F";
        }
        if (name is null or nameof(AudioPlayer.Duration))
        {
            Position.Maximum = LockedProgress.Maximum = Math.Max(audio.Duration, 0.1);
            DurationText.Text = Clock.Text(audio.Duration);
        }
        if (name is null or nameof(AudioPlayer.CurrentTime) or nameof(AudioPlayer.Duration))
        {
            Position.Value = LockedProgress.Value = audio.CurrentTime;
            var time = Clock.Text(audio.CurrentTime);
            if (TimeText.Text != time) TimeText.Text = time;
        }
        if (name is null or nameof(AudioPlayer.Rate)) Speeds.SelectedIndex = AudioPlayer.Rates.ToList().IndexOf(audio.Rate);
        if (mock is not null && name is null or nameof(AudioPlayer.IsPlaying) or nameof(AudioPlayer.CurrentUnit)) LockedText.Text = mock?.RecordingStatus ?? "";
        if (name is null or nameof(AudioPlayer.Error))
        {
            var hasFailed = audio.Error is not null;
            FailureText.Text = audio.Error is { } error ? L.T("Can’t play the audio: %@", error) : "";
            ToolTipService.SetToolTip(FailureText, hasFailed ? FailureText.Text : null);
            Failure.Visibility = Controls.Visible(hasFailed);
            PlaybackControls.Visibility = Controls.Visible(mock is null && !hasFailed);
            LockedStatus.Visibility = Controls.Visible(mock is not null && !hasFailed);
            if (hasFailed) FrameworkElementAutomationPeer.FromElement(FailureText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        isUpdating = false;
    }

    /// <summary>In a narrow window, the slider is worth more than the controls that also have shortcuts or are rarely used.</summary>
    private void Fit(object sender, SizeChangedEventArgs args)
    {
        var visibility = Controls.Visible(args.NewSize.Width >= WidthOfAllControls);
        foreach (var control in new FrameworkElement[] { BackButton, ForwardButton, DurationText, Speeds }) control.Visibility = visibility;
    }

    private void Toggle(object sender, RoutedEventArgs args) => toggle();

    private void SkipBack(object sender, RoutedEventArgs args) => audio.Skip(-5);

    private void SkipForward(object sender, RoutedEventArgs args) => audio.Skip(5);

    private void Seek(object sender, RangeBaseValueChangedEventArgs args)
    {
        if (!isUpdating) audio.Seek(args.NewValue);
    }

    private void ChangeSpeed(object sender, SelectionChangedEventArgs args)
    {
        if (!isUpdating && Speeds.SelectedIndex >= 0) audio.Rate = AudioPlayer.Rates[Speeds.SelectedIndex];
    }

    /// <summary>The clock of a mock exam stopped together with its recording, so both have to start again.</summary>
    private void Retry(object sender, RoutedEventArgs args)
    {
        if (mock is not null) mock.Play();
        else toggle();
    }

    private sealed partial class TimeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language) => Clock.Text(System.Convert.ToDouble(value, L.Culture));

        public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
    }
}
