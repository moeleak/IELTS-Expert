using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Review;

/// <summary>The transcript when reviewing listening; click a sentence to play it.</summary>
internal static class TranscriptPane
{
    public static ScrollViewer Create(QuestionContext context, Transcript transcript)
    {
        var column = new StackPanel { Spacing = 4, Padding = new Thickness(20) };
        var rows = new Dictionary<int, Button>();
        int? playing = null;
        void Show(int index)
        {
            var isEvidence = context.Session.Evidence?.Contains(index) == true;
            rows[index].Style = Styles.Find(isEvidence ? "EvidenceSentenceStyle" : index == playing ? "PlayingSentenceStyle" : "SentenceStyle");
            AutomationProperties.SetItemStatus(rows[index], isEvidence ? L.T("Quote") : "");
        }

        foreach (var sentence in transcript.Sentences)
        {
            var row = new Button { Content = new TextBlock { Text = sentence.Text, FontSize = context.Size, TextWrapping = TextWrapping.Wrap }, AllowFocusOnInteraction = false };
            row.Click += (_, _) => context.Run.Play(sentence);
            AutomationProperties.SetAutomationId(row, $"sentence-{sentence.Index}");
            AutomationProperties.SetName(row, sentence.Text);
            rows[sentence.Index] = row;
            column.Children.Add(row);
        }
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
            }
            tracker.Changed += Follow;
            Follow(tracker.Current);
        }
        return Scrolling.Page(column, "transcript", L.T("Transcript"));
    }
}
