using IELTSExpert.Core.Practice;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Exam.Computer;

/// <summary>The time in the header. It flashes when 10 and 5 minutes remain.</summary>
internal sealed partial class ExamTimeLabel : UserControl
{
    private readonly TextBlock label;

    public ExamTimeLabel(ExamTheme theme)
    {
        IsTabStop = false;
        Content = label = theme.FixedLabel("", 13);
        AutomationProperties.SetAutomationId(label, "exam-time");
    }

    public void Show(double? remaining, double elapsed)
    {
        var isAlerting = ExamClock.IsAlerting(remaining);
        var text = ExamClock.Text(remaining, elapsed);
        if (label.Text != text) label.Text = text;
        label.FontWeight = isAlerting ? FontWeights.Bold : FontWeights.Normal;
        label.Opacity = isAlerting && (int)elapsed % 2 == 0 ? 0.25 : 1;
        ToolTipService.SetToolTip(label, Clock.Text(remaining ?? elapsed));
    }
}
