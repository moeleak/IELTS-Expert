using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Text;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Reading;

/// <summary>The passage. The gaps of heading questions are right above their paragraphs.</summary>
internal static class PassagePane
{
    public static ScrollViewer Create(QuestionContext context, Passage passage)
    {
        var theme = context.Theme;
        var contents = passage.Paragraphs.Select(paragraph => new ParagraphContent(paragraph)).ToList();
        var column = new StackPanel
        {
            Spacing = theme is null ? 14 : 16,
            Padding = theme is null ? new Thickness(24) : new Thickness(16, 24, 16, 24),
            MaxWidth = theme is null ? 820 : double.PositiveInfinity,
            Children = { context.Text(new TextContent(passage.Title), "title", TextRole.PassageTitle) },
        };
        var paragraphs = new List<FrameworkElement>();
        foreach (var (index, paragraph) in passage.Paragraphs.Index())
        {
            var text = context.Text(new TextContent(contents[index].Text), ReadingOrder.Paragraph(index), paragraph.Role == ParagraphRole.Note ? TextRole.ArticleNote : TextRole.Article);
            FrameworkElement line = paragraph.Label is { } letter ? text.WithLeading(Letter(context, letter), 10) : text;
            var view = new StackPanel { Spacing = 6 };
            if (context.Unit.HeadingAbove(index) is { } gap) view.Children.Add(Slots.Create(context, gap.Group, gap.Matching, gap.Question.Number, look: null));
            view.Children.Add(line);
            paragraphs.Add(view);
            column.Children.Add(view);
        }
        context.Follow(name =>
        {
            if (name is not (null or nameof(ExamSession.Evidence))) return;
            var evidence = context.Session.Evidence;
            var ranges = new List<(string Anchor, TextSpan Range)>();
            foreach (var (index, content) in contents.Index())
            {
                if (evidence is not null && content.Range(evidence.First, evidence.Last) is { } range) ranges.Add((ReadingOrder.Paragraph(index), range));
            }
            context.Annotations.ShowEvidence(ranges);
            // Only for a new request, not when the same evidence is shown in another text size.
            if (name is not null && evidence is not null && contents.ParagraphOf(evidence.First, evidence.Last) is { } target) paragraphs[target].WhenReady(() => paragraphs[target].StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true }));
        });
        return Scrolling.Page(column, "passage", passage.Title, isText: true);
    }

    private static TextBlock Letter(QuestionContext context, string letter)
    {
        var look = context.Look();
        var label = new TextBlock { Text = letter, FontFamily = look.Font, FontSize = look.Size, FontWeight = FontWeights.Bold, MinWidth = 18, Height = look.Line.Height };
        if (context.Theme is { } theme) label.Foreground = theme[color => color.Text];
        return label;
    }
}
