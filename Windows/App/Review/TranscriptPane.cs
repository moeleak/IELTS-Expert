using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Review;

/// <summary>A sentence of the transcript.</summary>
internal sealed partial class SentenceButton : Button;

/// <summary>The transcript when reviewing listening, with the time at which each sentence starts. Click a sentence to play it.</summary>
internal static class TranscriptPane
{
    public static ScrollViewer Create(QuestionContext context, Transcript transcript)
    {
        var column = new StackPanel { Spacing = 4, Padding = new Thickness(20) };
        var rows = new Dictionary<int, SentenceButton>();
        int? playing = null;
        void Show(int index)
        {
            var isEvidence = context.Session.Evidence?.Contains(index) == true;
            rows[index].Style = Styles.Find(isEvidence ? "EvidenceSentenceStyle" : index == playing ? "PlayingSentenceStyle" : "SentenceStyle");
            AutomationProperties.SetItemStatus(rows[index], isEvidence ? L.T("Quote") : "");
        }

        // The smaller time stands on the first line of the sentence. The letters of Segoe UI rise 1.08 times their size above it.
        var timeSize = Math.Round(context.Size * 0.85);
        var drop = Math.Round((context.Size - timeSize) * 1.08);
        foreach (var sentence in transcript.Sentences)
        {
            var start = new TextBlock { Text = Clock.Text(sentence.Start / 1000.0), Style = Styles.Find("StartTimeStyle"), FontSize = timeSize, Margin = new Thickness(0, drop, 0, 0) };
            var text = new TextBlock { Text = sentence.Text, FontSize = context.Size, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(text, 1);
            var content = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { start, text } };
            var row = new SentenceButton { Content = content, AllowFocusOnInteraction = false };
            row.Click += (_, _) => context.Run.Play(sentence);
            AutomationProperties.SetAutomationId(row, $"sentence-{sentence.Index}");
            AutomationProperties.SetName(row, $"{start.Text} {sentence.Text}");
            rows[sentence.Index] = row;
            column.Children.Add(row);
        }
        // The Tab key would need a long time for all sentences.
        var arrows = new ArrowRow(column);
        void ShowStop() => arrows.Show([.. rows.Values], playing is { } index ? rows.GetValueOrDefault(index) : null);
        ShowStop();
        context.Follow(name =>
        {
            if (name is not (null or nameof(ExamSession.Evidence))) return;
            foreach (var index in rows.Keys) Show(index);
            // Only for a new request, not when the same evidence is shown in another text size.
            if (name is not null && context.Session.Evidence is { } evidence && rows.TryGetValue(evidence.First, out var target))
            {
                target.WhenReady(() => target.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true }));
            }
        });
        if (context.Run.Audio is { } audio)
        {
            var tracker = context.Keep(new SentenceTracker(audio, [.. transcript.Sentences]));
            void Follow(int? current)
            {
                var previous = playing;
                playing = current;
                foreach (var index in new[] { previous, current }) if (index is { } changed && rows.ContainsKey(changed)) Show(changed);
                ShowStop();
            }
            tracker.Changed += Follow;
            Follow(tracker.Current);
        }
        return Scrolling.Page(column, "transcript", L.T("Transcript"));
    }
}
