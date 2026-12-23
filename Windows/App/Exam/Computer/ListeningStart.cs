using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Exam.Computer;

/// <summary>The notice shown before a listening test starts. The questions stay visible behind it.</summary>
internal sealed partial class ListeningStart : UserControl
{
    private static readonly SolidColorBrush White = new(Colors.White);

    public ListeningStart(ExamRun run, Action leave)
    {
        IsTabStop = false;
        var isMock = run.Session.IsMock;
        var content = new StackPanel { Spacing = 20, MaxWidth = 720, Padding = new Thickness(40), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(new FontIcon { Glyph = "\uE7F6", FontSize = 96, Foreground = White });
        content.Children.Add(Text("You will be listening to an audio clip during this test." + (isMock ? " You will not be permitted to pause or rewind the audio while answering the questions." : "")));
        content.Children.Add(Text("To continue, click Play."));
        if (run.Audio?.Error is { } error)
        {
            var failure = Text(L.T("Can’t play the audio: %@", error));
            AutomationProperties.SetAutomationId(failure, "audio-failure");
            content.Children.Add(failure);
        }
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new FontIcon { Glyph = "\uF5B0", FontSize = 16, Foreground = White }, Text("Play") } };
        var play = ExamTheme.Button(new Border { Child = label, Padding = new Thickness(22, 13, 22, 13), Background = new SolidColorBrush(Colors.Black), CornerRadius = new CornerRadius(3) }, "Play", run.Play, "start-audio");
        play.HorizontalAlignment = HorizontalAlignment.Center;
        content.Children.Add(play);
        var exit = ExamTheme.Button(Text("Exit"), "Exit", leave, "exit-exam");
        exit.HorizontalAlignment = HorizontalAlignment.Center;
        exit.Opacity = 0.8;
        exit.Padding = ExamTheme.TextButtonPadding;
        content.Children.Add(exit);
        Content = new Grid { Background = new SolidColorBrush(ColorHelper.FromArgb(184, 0, 0, 0)), Children = { new ScrollViewer { Content = content, VerticalAlignment = VerticalAlignment.Center } } };
        AutomationProperties.SetAutomationId(this, "listening-start");
        AutomationProperties.SetName(this, "Listening");
        // Return starts the test, too.
        play.FocusWhenLoaded();
    }

    private static TextBlock Text(string text) => new() { Text = text, FontFamily = ExamTheme.Font, FontSize = 16, Foreground = White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
}
