using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Text;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Questions;
using IELTSExpert.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Writing;

/// <summary>The task and its picture, for both appearances.</summary>
internal static class WritingTaskView
{
    /// <param name="annotations">Stores and shows the annotations of the task.</param>
    /// <param name="theme">Null in the native appearance.</param>
    /// <param name="size">The size of the text.</param>
    public static void AddTask(this StackPanel column, WritingTask task, PackReader reader, AnnotationScope annotations, ExamTheme? theme, double size)
    {
        foreach (var (index, paragraph) in task.Prompt.Index())
        {
            var anchor = $"prompt/{index}";
            var text = new AnnotatedText(new TextContent(paragraph), new TextLook(theme, size, IsBold: theme is not null), anchor) { Identifier = anchor };
            annotations.Register(text);
            column.Children.Add(text);
        }
        if (task.Image is { } image) column.Children.Add(new PackImage(reader, image, corner: theme is null ? 8 : 0) { HorizontalAlignment = HorizontalAlignment.Left });
    }
}
