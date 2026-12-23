using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Exam.Computer;

/// <summary>Bottom navigation of a writing exam: both tasks and whether something was written for them.</summary>
internal sealed partial class TaskNavigation : UserControl
{
    /// <param name="isSubmitting">On the submission page there is no current part.</param>
    /// <param name="show">Opens a task.</param>
    public TaskNavigation(ExamTheme theme, WritingRun run, bool isSubmitting, Action<int> show)
    {
        IsTabStop = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var row = new Grid();
        var updates = new List<Action>();
        foreach (var (index, task) in run.Tasks.Index())
        {
            var isActive = index == run.Index && !isSubmitting;
            var title = theme.Label($"Part {task.Task}", color: color => color.Navigation);
            var progress = theme.Label("", color: color => color.Faint);
            var track = new Border { Height = 3, VerticalAlignment = VerticalAlignment.Top };
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(20, 0, 20, 0), Children = { title } };
            if (isActive) title.FontWeight = FontWeights.SemiBold;
            else content.Children.Add(progress);
            content.HorizontalAlignment = isActive ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            var area = new Grid { Background = ExamTheme.Transparent, Children = { content } };
            if (isActive) area.Children.Add(track);
            var button = ExamTheme.Button(area, $"Part {task.Task}", () => show(index), $"part-{index + 1}");
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.VerticalAlignment = VerticalAlignment.Stretch;
            row.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(button, index);
            row.Children.Add(button);
            updates.Add(() =>
            {
                var isAttempted = run.WordCount(index) > 0;
                progress.Text = $"{(isAttempted ? 1 : 0)} of 1";
                track.Background = theme[color => isAttempted ? color.Answered : color.Track];
                AutomationProperties.SetItemStatus(button, progress.Text);
            });
        }
        Content = row;
        this.Follow(run, name => { if (name is null or nameof(WritingRun.Texts)) foreach (var update in updates) update(); });
    }
}
