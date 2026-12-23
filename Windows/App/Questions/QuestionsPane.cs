using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Text;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Questions;

/// <summary>All questions of a unit.</summary>
internal static class QuestionsPane
{
    /// <param name="showsBanner">In the exam style, the listening instructions scroll with the questions.</param>
    public static ScrollViewer Create(QuestionContext context, bool showsBanner = false)
    {
        var (unit, theme) = (context.Unit, context.Theme);
        var column = new StackPanel { Spacing = theme is null ? 32 : 52 };
        if (theme is not null)
        {
            // The arrows are in the bottom-right corner. Leave room so that the last question can scroll above them.
            column.Padding = showsBanner ? new Thickness(16, 16, 16, 112) : new Thickness(16, 24, 16, 120);
            if (showsBanner)
            {
                var banner = new ExamBanner(theme, unit.Part, unit.Instructions) { Margin = new Thickness(0, 0, 0, -24) };
                column.Children.Add(banner);
            }
        }
        else
        {
            column.Padding = new Thickness(24);
            column.MaxWidth = 900;
            var instructions = new TextContent(unit.Instructions);
            if (instructions.Length > 0) column.Children.Add(new Text.AnnotatedText(instructions, context.Look(TextRole.Instructions)));
        }
        foreach (var group in unit.Groups) column.Children.Add(GroupView.Create(context, group));
        return Scrolling.Page(column, "questions", $"{context.Session.Subject.PartName} {unit.Part}");
    }
}
